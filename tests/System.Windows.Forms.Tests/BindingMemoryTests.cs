using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

/// <summary>A list or an object that lives long doesn't keep the controls of a disposed form.</summary>
public class BindingMemoryTests : HeadlessTest
{
    private sealed class Person : INotifyPropertyChanged
    {
        private string? _name;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string? Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
        public bool HasListeners => PropertyChanged is not null;
    }

    /// <summary>Counts its listeners.</summary>
    private sealed class CountingList : BindingList<Person>, IBindingList
    {
        private ListChangedEventHandler? _listChanged;
        public int Listeners => _listChanged?.GetInvocationList().Length ?? 0;
        event ListChangedEventHandler? IBindingList.ListChanged
        {
            add => _listChanged += value;
            remove => _listChanged -= value;
        }

        protected override void OnListChanged(ListChangedEventArgs e) => _listChanged?.Invoke(this, e);
    }

    private sealed class WatchedSource : BindingSource
    {
        private static readonly object s_disposed =
            typeof(Component).GetField("s_eventDisposed", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

        public int DisposedListeners => Events[s_disposed]?.GetInvocationList().Length ?? 0;
    }

    public static TheoryData<string, string> Cases
    {
        get
        {
            TheoryData<string, string> cases = [];
            foreach (string control in new[] { "Grid", "ListBox", "CheckedListBox", "ComboBox", "TextBox", "ComboBoxColumn" })
            {
                foreach (string source in new[] { "BindingList", "ObservableCollection", "BindingSource", "List" })
                {
                    cases.Add(control, source);
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DisposedForm_IsReleased(string control, string sourceKind)
    {
        CountingList list = [new() { Name = "Ada" }];
        object source = sourceKind switch
        {
            "BindingList" => list,
            "ObservableCollection" => new ObservableCollection<Person>(list),
            "BindingSource" => new WatchedSource { DataSource = list },
            _ => new List<Person>(list),
        };

        int listeners = list.Listeners;
        WeakReference[] references = ShowAndDispose(control, source);

        // The window manager remembers the control that had the focus before.
        using Form next = new();
        TextBox[] boxes = [new(), new()];
        next.Controls.AddRange(boxes);
        next.Show();
        boxes[1].Focus();
        boxes[0].Focus();
        for (int i = 0; i < 100 && references.Any(reference => reference.IsAlive); i++)
        {
            // The timer of a caret is released once its time has passed.
            Application.DoEvents();
            Thread.Sleep(i);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.DoesNotContain(references, reference => reference.IsAlive);
        Assert.Equal(listeners, list.Listeners);
        Assert.Equal(0, (source as WatchedSource)?.DisposedListeners ?? 0);
        list.Add(new() { Name = "Bob" });
        list[0].Name = "Eve";
        GC.KeepAlive(source);
    }

    [Fact]
    public void DisposedControl_KeepsItsSelectedValue_AndTheFormItsPosition()
    {
        CountingList list = [new() { Name = "Ada" }, new() { Name = "Bob" }];
        using Form form = new();
        ComboBox combo = new() { ValueMember = "Name", DataSource = list };
        form.Controls.Add(combo);
        form.Show();
        combo.SelectedIndex = 1;
        combo.Dispose();
        Assert.Equal(1, form.BindingContext![list].Position);

        ListBox next = new() { DisplayMember = "Name", DataSource = list };
        form.Controls.Add(next);
        Assert.Equal(1, next.SelectedIndex);
        list.Add(new() { Name = "Cid" });
        Assert.Equal(3, next.Items.Count);
    }

    [Fact]
    public void HandlerOfTheApplication_StaysAfterTheForm()
    {
        CountingList list = [new() { Name = "Ada" }];
        using Form form = new();
        form.Show();
        int raised = 0;
        ((CurrencyManager)form.BindingContext![list]).ListChanged += (sender, e) => raised++;
        form.Dispose();
        list.Add(new() { Name = "Bob" });
        Assert.Equal(1, raised);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WorkerThreadChanges_AreReportedOnTheUIThread(bool bindingList)
    {
        Person[] people = [new() { Name = "Ada" }, new() { Name = "Bob" }];
        using BindingSource source = new() { DataSource = bindingList ? new BindingList<Person>(people) : people };
        using Form form = new();
        TextBox box = new();
        form.Controls.Add(box);
        box.DataBindings.Add("Text", source, "Name");
        form.Show();
        List<Thread> threads = [];
        source.ListChanged += (sender, e) => threads.Add(Thread.CurrentThread);

        void ChangeOnWorker()
        {
            Thread worker = new(() =>
            {
                for (int i = 0; i <= 100; i++)
                {
                    people[0].Name = "Name " + i;
                }
            });
            worker.Start();
            worker.Join();
        }

        // Off by default.
        Assert.False(source.RaiseEventsOnUIThread);
        source.RaiseEventsOnUIThread = true;
        ChangeOnWorker();
        Assert.Empty(threads);
        Assert.Equal("Ada", box.Text);
        Application.DoEvents();
        Assert.Equal("Name 100", box.Text);
        Assert.Same(Thread.CurrentThread, Assert.Single(threads));

        people[0].Name = "Eve";
        Assert.Equal("Eve", box.Text);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ShowAndDispose(string kind, object source)
    {
        Form form = new();
        Control control = Create(kind, source);
        form.Controls.Add(control);
        form.Show();
        Application.DoEvents();
        form.Close();
        form.Dispose();
        return [new(form), new(control)];
    }

    private static Control Create(string kind, object source)
    {
        switch (kind)
        {
            case "Grid":
                return new DataGridView { DataSource = source };
            case "ListBox":
                return new ListBox { DisplayMember = "Name", DataSource = source };
            case "CheckedListBox":
                return new CheckedListBox { DisplayMember = "Name", DataSource = source };
            case "ComboBox":
                return new ComboBox { DisplayMember = "Name", DataSource = source };
            case "ComboBoxColumn":
                DataGridView grid = new();
                grid.Columns.Add(new DataGridViewComboBoxColumn { DisplayMember = "Name", DataSource = source });
                grid.Rows.Add("Ada");
                return grid;
            default:
                TextBox box = new();
                box.DataBindings.Add("Text", source, "Name");
                return box;
        }
    }
}
