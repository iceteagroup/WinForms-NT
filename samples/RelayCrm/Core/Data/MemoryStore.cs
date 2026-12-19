// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace RelayCrm.Data
{
	/// <summary>
	///  The in-memory store of the sample: the tables of the Relay CRM database (RelayDbContext, EF Core and SQLite in
	///  the original) as lists of entities, behind the same <see cref="IUnitOfWork"/> and <see cref="IRepository{T}"/>
	///  the services of RelayCrm.Core use. It keeps the sample self-contained (no database engine, no native library,
	///  nothing written to disk) and the services unchanged.
	/// </summary>
	/// <remarks>
	///  What it does that EF Core did for the services:
	///  <list type="bullet">
	///   <item>LINQ queries run on the lists (<see cref="EnumerableQuery{T}"/>), with the null propagation of SQL: a
	///   navigation that is null (<c>t.Deal.Title</c> of a task without a deal) gives null or the default value instead
	///   of throwing, as the SQL join did.</item>
	///   <item>Queries without tracking return copies of the entities; tracked queries the stored ones, whose changes
	///   <see cref="IUnitOfWork.Save"/> commits.</item>
	///   <item>Save assigns the ids of new entities, the CreatedAt/UpdatedAt stamps (RelayDbContext.SaveChanges), keeps
	///   foreign keys and navigations in step (a changed CompanyId moves the Company, a navigation set on a new entity
	///   sets its key), and sets to null the references to removed entities (ON DELETE SET NULL).</item>
	///  </list>
	///  Changes to tracked entities are visible as soon as they are made, not only after Save (one process, one user).
	/// </remarks>
	public sealed class MemoryStore
	{
		private readonly Dictionary<Type, IList> tables = new Dictionary<Type, IList>();
		private readonly Dictionary<Type, int> nextIds = new Dictionary<Type, int>();
		private readonly object sync = new object();

		/// <summary>The store of the process.</summary>
		/// <remarks>Created on first use: the static fields it needs (<see cref="EntityTypes"/>) are initialized by then.</remarks>
		public static MemoryStore Instance => s_instance.Value;

		private static readonly Lazy<MemoryStore> s_instance = new Lazy<MemoryStore>(() => new MemoryStore());

		private MemoryStore()
		{
			Clear();
		}

		/// <summary>Whether the store has no users (not seeded yet).</summary>
		public bool IsEmpty => Table<User>().Count == 0;

		/// <summary>Removes every record.</summary>
		public void Clear()
		{
			lock (this.sync)
			{
				this.tables.Clear();
				this.nextIds.Clear();
				foreach (var type in EntityTypes)
					this.tables[type] = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
			}
		}

		/// <summary>The number of records of a table (tests).</summary>
		public int Count<T>() where T : Entity => Table<T>().Count;

		/// <summary>A new unit of work over the store.</summary>
		public IUnitOfWork Open() => new MemoryUnitOfWork(this);

		internal static readonly Type[] EntityTypes =
		{
			typeof(User), typeof(Company), typeof(Contact), typeof(Pipeline), typeof(Stage), typeof(Deal), typeof(Activity), typeof(CrmTask), typeof(Tag)
		};

		internal List<T> Table<T>() where T : Entity => (List<T>)this.tables[typeof(T)];

		internal IList Table(Type type) => this.tables[type];

		internal object Sync => this.sync;

		internal int NextId(Type type)
		{
			if (!this.nextIds.TryGetValue(type, out var next))
			{
				next = 1;
				foreach (Entity entity in this.tables[type])
					next = Math.Max(next, entity.Id + 1);
			}

			this.nextIds[type] = next + 1;
			return next;
		}

		internal Entity Find(Type type, int id)
		{
			foreach (Entity entity in this.tables[type])
			{
				if (entity.Id == id)
					return entity;
			}

			return null;
		}
	}

	/// <summary>One unit of work of <see cref="MemoryStore"/>: pending additions and removals, the tracked entities.</summary>
	internal sealed class MemoryUnitOfWork : IUnitOfWork
	{
		private readonly MemoryStore store;
		private readonly List<Entity> added = new List<Entity>();
		private readonly List<Entity> removed = new List<Entity>();
		// tracked entities and the values of their properties when they were read (to know what changed).
		private readonly Dictionary<Entity, Dictionary<PropertyInfo, object>> tracked = new Dictionary<Entity, Dictionary<PropertyInfo, object>>(ReferenceEqualityComparer.Instance);

		public MemoryUnitOfWork(MemoryStore store)
		{
			this.store = store;
			this.Users = new MemoryRepository<User>(this);
			this.Companies = new MemoryRepository<Company>(this);
			this.Contacts = new MemoryRepository<Contact>(this);
			this.Pipelines = new MemoryRepository<Pipeline>(this);
			this.Stages = new MemoryRepository<Stage>(this);
			this.Deals = new MemoryRepository<Deal>(this);
			this.Activities = new MemoryRepository<Activity>(this);
			this.Tasks = new MemoryRepository<CrmTask>(this);
			this.Tags = new MemoryRepository<Tag>(this);
		}

		public IRepository<User> Users { get; }
		public IRepository<Company> Companies { get; }
		public IRepository<Contact> Contacts { get; }
		public IRepository<Pipeline> Pipelines { get; }
		public IRepository<Stage> Stages { get; }
		public IRepository<Deal> Deals { get; }
		public IRepository<Activity> Activities { get; }
		public IRepository<CrmTask> Tasks { get; }
		public IRepository<Tag> Tags { get; }

		internal MemoryStore Store => this.store;

		internal void Track(Entity entity)
		{
			if (entity != null && !this.tracked.ContainsKey(entity))
				this.tracked[entity] = Snapshot(entity);
		}

		internal void Add(Entity entity)
		{
			if (entity != null && !this.added.Contains(entity))
				this.added.Add(entity);
		}

		internal void Remove(Entity entity)
		{
			if (entity == null)
				return;

			if (!this.added.Remove(entity))
				this.removed.Add(entity);
		}

		public int Save()
		{
			lock (this.store.Sync)
			{
				var now = DateTime.Now;
				var changes = 0;

				foreach (var entity in this.removed)
				{
					if (this.store.Table(entity.GetType()).Contains(entity))
					{
						this.store.Table(entity.GetType()).Remove(entity);
						changes++;
					}
				}

				// new entities, and those they reference that are not stored yet (the seeder adds whole graphs).
				var pending = new List<Entity>(this.added);
				for (var i = 0; i < pending.Count; i++)
				{
					foreach (var link in Links.Of(pending[i].GetType()))
					{
						if (link.Navigation.GetValue(pending[i]) is Entity target && !pending.Contains(target) && !this.store.Table(target.GetType()).Contains(target))
							pending.Add(target);
					}
				}

				foreach (var entity in pending)
				{
					if (entity.Id == 0)
						entity.Id = this.store.NextId(entity.GetType());
					if (entity.CreatedAt == default)
						entity.CreatedAt = now;
					entity.UpdatedAt = now;
					this.store.Table(entity.GetType()).Add(entity);
					changes++;
				}

				foreach (var pair in this.tracked)
				{
					if (pending.Contains(pair.Key) || !this.store.Table(pair.Key.GetType()).Contains(pair.Key))
						continue;

					if (pair.Value.Any(p => !Equals(p.Key.GetValue(pair.Key), p.Value)))
					{
						pair.Key.UpdatedAt = now;
						changes++;
					}
				}

				FixUp(pending);

				this.added.Clear();
				this.removed.Clear();
				foreach (var entity in this.tracked.Keys.ToList())
					this.tracked[entity] = Snapshot(entity);

				return changes;
			}
		}

		// Keys and navigations in step, references to removed records cleared.
		private void FixUp(List<Entity> pending)
		{
			foreach (var type in MemoryStore.EntityTypes)
			{
				var links = Links.Of(type);
				if (links.Length == 0)
					continue;

				foreach (Entity entity in this.store.Table(type))
				{
					this.tracked.TryGetValue(entity, out var before);
					foreach (var link in links)
					{
						var key = link.Key.GetValue(entity);
						var target = (Entity)link.Navigation.GetValue(entity);
						var keyChanged = before != null && !Equals(before[link.Key], key);
						if (keyChanged || (target == null && key != null))
						{
							// the key decides: the navigation follows it.
							var found = key == null ? null : this.store.Find(link.Navigation.PropertyType, (int)key);
							link.Navigation.SetValue(entity, found);
							if (found == null && key != null && link.Key.PropertyType != typeof(int))
								link.Key.SetValue(entity, null);
						}
						else if (target != null)
						{
							if (!this.store.Table(target.GetType()).Contains(target))
							{
								// the record it points to was removed: ON DELETE SET NULL.
								link.Navigation.SetValue(entity, null);
								if (link.Key.PropertyType != typeof(int))
									link.Key.SetValue(entity, null);
							}
							else if (!Equals(key, target.Id))
							{
								link.Key.SetValue(entity, target.Id);
							}
						}
					}
				}
			}
		}

		private static Dictionary<PropertyInfo, object> Snapshot(Entity entity)
		{
			var values = new Dictionary<PropertyInfo, object>();
			foreach (var property in Links.Scalars(entity.GetType()))
				values[property] = property.GetValue(entity);
			return values;
		}

		public void Dispose()
		{
			this.added.Clear();
			this.removed.Clear();
			this.tracked.Clear();
		}
	}

	/// <summary>The foreign keys of the entities (CompanyId and Company...) and their scalar properties.</summary>
	internal static class Links
	{
		internal sealed class Link
		{
			public PropertyInfo Key;
			public PropertyInfo Navigation;
		}

		private static readonly Dictionary<Type, Link[]> links = new Dictionary<Type, Link[]>();
		private static readonly Dictionary<Type, PropertyInfo[]> scalars = new Dictionary<Type, PropertyInfo[]>();

		public static Link[] Of(Type type)
		{
			lock (links)
			{
				if (!links.TryGetValue(type, out var result))
				{
					result = type.GetProperties()
						.Where(p => typeof(Entity).IsAssignableFrom(p.PropertyType) && p.CanWrite)
						.Select(p => new Link { Navigation = p, Key = type.GetProperty(p.Name + "Id") })
						.Where(l => l.Key != null)
						.ToArray();
					links[type] = result;
				}

				return result;
			}
		}

		public static PropertyInfo[] Scalars(Type type)
		{
			lock (scalars)
			{
				if (!scalars.TryGetValue(type, out var result))
				{
					result = type.GetProperties()
						.Where(p => p.CanWrite && p.CanRead && (p.PropertyType.IsValueType || p.PropertyType == typeof(string)) && p.Name != nameof(Entity.UpdatedAt))
						.ToArray();
					scalars[type] = result;
				}

				return result;
			}
		}
	}

	/// <summary>A table of the store as <see cref="IRepository{T}"/>.</summary>
	internal sealed class MemoryRepository<T> : IRepository<T> where T : Entity
	{
		private static readonly Func<object, object> clone = (Func<object, object>)typeof(object)
			.GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)
			.CreateDelegate(typeof(Func<object, object>));

		private readonly MemoryUnitOfWork uow;

		public MemoryRepository(MemoryUnitOfWork uow)
		{
			this.uow = uow;
		}

		public IQueryable<T> Query(bool tracking = false)
		{
			List<T> rows;
			lock (this.uow.Store.Sync)
				rows = this.uow.Store.Table<T>().ToList();

			return new MemoryQuery<T>(new MemoryQueryProvider(this.uow, tracking), Expression.Constant(rows.AsQueryable()));
		}

		public T Get(int id)
		{
			T entity;
			lock (this.uow.Store.Sync)
				entity = this.uow.Store.Table<T>().FirstOrDefault(e => e.Id == id);
			this.uow.Track(entity);
			return entity;
		}

		public void Add(T entity) => this.uow.Add(entity);

		public void Remove(T entity) => this.uow.Remove(entity);

		internal static object Copy(object value) => value is Entity entity ? clone(entity) : value;
	}

	/// <summary>A query over a table: LINQ to objects with SQL's null propagation (see <see cref="MemoryStore"/>).</summary>
	internal sealed class MemoryQuery<T> : IOrderedQueryable<T>
	{
		private readonly MemoryQueryProvider provider;

		public MemoryQuery(MemoryQueryProvider provider, Expression expression)
		{
			this.provider = provider;
			this.Expression = expression;
		}

		public Type ElementType => typeof(T);

		public Expression Expression { get; }

		public IQueryProvider Provider => this.provider;

		public IEnumerator<T> GetEnumerator()
		{
			var inner = ((IQueryProvider)new EnumerableQuery<T>(Enumerable.Empty<T>())).CreateQuery<T>(NullSafe.Rewrite(this.Expression));
			foreach (var item in inner)
				yield return (T)this.provider.Result(item);
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	internal sealed class MemoryQueryProvider : IQueryProvider
	{
		private readonly MemoryUnitOfWork uow;
		private readonly bool tracking;

		public MemoryQueryProvider(MemoryUnitOfWork uow, bool tracking)
		{
			this.uow = uow;
			this.tracking = tracking;
		}

		public IQueryable CreateQuery(Expression expression)
		{
			var element = expression.Type.GetInterfaces().Concat(new[] { expression.Type })
				.First(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>)).GetGenericArguments()[0];
			return (IQueryable)Activator.CreateInstance(typeof(MemoryQuery<>).MakeGenericType(element), this, expression);
		}

		public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new MemoryQuery<TElement>(this, expression);

		public object Execute(Expression expression) => Execute<object>(expression);

		public TResult Execute<TResult>(Expression expression)
		{
			var result = ((IQueryProvider)new EnumerableQuery<TResult>(Enumerable.Empty<TResult>())).Execute<TResult>(NullSafe.Rewrite(expression));
			return (TResult)Result(result);
		}

		// a tracked entity is registered with the unit of work; an untracked one is a copy, as EF Core's AsNoTracking.
		internal object Result(object item)
		{
			if (item is Entity entity)
			{
				if (this.tracking)
					this.uow.Track(entity);
				else
					return MemoryRepository<Entity>.Copy(entity);
			}

			return item;
		}
	}

	/// <summary>
	///  Rewrites a query so that member accesses and instance calls on a null navigation give null (or the default value)
	///  instead of throwing, as a SQL join does: <c>c.Company.Name</c> becomes <c>c.Company == null ? null : c.Company.Name</c>.
	/// </summary>
	internal sealed class NullSafe : ExpressionVisitor
	{
		private static readonly NullSafe instance = new NullSafe();

		public static Expression Rewrite(Expression expression) => instance.Visit(expression);

		protected override Expression VisitMember(MemberExpression node)
		{
			var target = Visit(node.Expression);
			var access = node.Update(target);
			return Guard(target, access);
		}

		protected override Expression VisitMethodCall(MethodCallExpression node)
		{
			var target = Visit(node.Object);
			var arguments = Visit(node.Arguments);
			var call = node.Update(target, arguments);
			return Guard(target, call);
		}

		private static Expression Guard(Expression target, Expression access)
		{
			// only what can be null at run time: references reached through a navigation or a string member.
			if (target == null || target.Type.IsValueType || target is ParameterExpression || target is ConstantExpression)
				return access;
			if (!(typeof(Entity).IsAssignableFrom(target.Type) || target.Type == typeof(string)))
				return access;
			return Expression.Condition(
				Expression.Equal(target, Expression.Constant(null, target.Type)),
				Expression.Default(access.Type),
				access);
		}
	}

	/// <summary>What the seeder of RelayCrm.Core adds its records to (the DbSets of RelayDbContext in the original).</summary>
	internal sealed class SeedContext : IDisposable
	{
		private readonly IUnitOfWork uow = MemoryStore.Instance.Open();

		public SeedSet<User> Users => new SeedSet<User>(this.uow.Users);
		public SeedSet<Company> Companies => new SeedSet<Company>(this.uow.Companies);
		public SeedSet<Contact> Contacts => new SeedSet<Contact>(this.uow.Contacts);
		public SeedSet<Pipeline> Pipelines => new SeedSet<Pipeline>(this.uow.Pipelines);
		public SeedSet<Stage> Stages => new SeedSet<Stage>(this.uow.Stages);
		public SeedSet<Deal> Deals => new SeedSet<Deal>(this.uow.Deals);
		public SeedSet<Activity> Activities => new SeedSet<Activity>(this.uow.Activities);
		public SeedSet<CrmTask> Tasks => new SeedSet<CrmTask>(this.uow.Tasks);
		public SeedSet<Tag> Tags => new SeedSet<Tag>(this.uow.Tags);

		public int SaveChanges() => this.uow.Save();

		public void Dispose() => this.uow.Dispose();
	}

	internal readonly struct SeedSet<T> where T : Entity
	{
		private readonly IRepository<T> repository;

		public SeedSet(IRepository<T> repository)
		{
			this.repository = repository;
		}

		public void Add(T entity) => this.repository.Add(entity);

		public void AddRange(IEnumerable<T> entities)
		{
			foreach (var entity in entities)
				this.repository.Add(entity);
		}
	}
}
