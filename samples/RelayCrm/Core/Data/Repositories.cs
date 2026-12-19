// From Relay CRM (github.com/MatteoITG/modernization-test, src/RelayCrm.Core/Data/Repositories.cs), the shared data and logic of the
// Windows Forms and Wisej.NET apps; see samples/RelayCrm/README.md. Changes for this sample are marked "WinForms-NT:".

using System;
using System.Linq;

namespace RelayCrm.Data
{
	/// <summary>
	/// Store-independent access to one aggregate.
	/// </summary>
	public interface IRepository<T> where T : Entity
	{
		/// <summary>Queryable for reading; tracked when the caller intends to change the results.</summary>
		IQueryable<T> Query(bool tracking = false);
		T Get(int id);
		void Add(T entity);
		void Remove(T entity);
	}

	/// <summary>
	/// One unit of work: the repositories of all aggregates over a single store session.
	/// Create one per operation and dispose it.
	/// </summary>
	public interface IUnitOfWork : IDisposable
	{
		IRepository<User> Users { get; }
		IRepository<Company> Companies { get; }
		IRepository<Contact> Contacts { get; }
		IRepository<Pipeline> Pipelines { get; }
		IRepository<Stage> Stages { get; }
		IRepository<Deal> Deals { get; }
		IRepository<Activity> Activities { get; }
		IRepository<CrmTask> Tasks { get; }
		IRepository<Tag> Tags { get; }
		int Save();
	}

	// WinForms-NT: the EF Core implementation (EfRepository, EfUnitOfWork) is replaced by the in-memory store of
	// MemoryStore.cs, which keeps the same demo data in the process (see samples/RelayCrm/README.md).

	/// <summary>
	/// Creates units of work; swap <see cref="Factory"/> to change the store.
	/// </summary>
	public static class Store
	{
		public static Func<IUnitOfWork> Factory { get; set; } = () => MemoryStore.Instance.Open(); // WinForms-NT: was new EfUnitOfWork()

		public static IUnitOfWork Open()
		{
			return Factory();
		}
	}
}
