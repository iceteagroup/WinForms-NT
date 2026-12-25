// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms.Tests;

/// <summary>The errors of INotifyDataErrorInfo in ErrorProvider, DataGridView and Binding.</summary>
public class DataErrorTests : HeadlessTest
{
    private sealed class Person : INotifyPropertyChanged, INotifyDataErrorInfo
    {
        private readonly Dictionary<string, string[]> _errors = [];
        private string _name = "Ada";

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                SetErrors(nameof(Name), value.Length == 0 ? ["Required"] : []);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        [Browsable(false)]
        public bool HasErrors => _errors.Count > 0;

        [Browsable(false)]
        public int HandlerCount => ErrorsChanged?.GetInvocationList().Length ?? 0;

        public IEnumerable GetErrors(string? propertyName) => _errors.GetValueOrDefault(propertyName ?? "", []);

        public void SetErrors(string property, params string[] errors)
        {
            _errors.Remove(property);
            if (errors.Length > 0)
            {
                _errors[property] = errors;
            }

            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(property));
        }
    }

    [Fact]
    public void ErrorProvider_FollowsTheErrorsOfTheCurrentItem()
    {
        BindingList<Person> people = [new(), new()];
        Form form = new();
        BindingSource source = new() { DataSource = people };
        TextBox box = new();
        form.Controls.Add(box);
        box.DataBindings.Add("Text", source, "Name", true, DataSourceUpdateMode.OnPropertyChanged);
        ErrorProvider provider = new(form) { DataSource = source };
        form.Show();
        DoEvents();

        box.Text = "";
        Assert.Equal("Required", provider.GetError(box));
        box.Text = "Grace";
        Assert.Equal("", provider.GetError(box));

        // Reported later, on another thread.
        Thread worker = new(() => people[0].SetErrors("Name", "Taken", "Too short"));
        worker.Start();
        worker.Join();
        DoEvents();
        Assert.Equal("Taken" + Environment.NewLine + "Too short", provider.GetError(box));

        source.Position = 1;
        Assert.Equal("", provider.GetError(box));
        Assert.Equal(0, people[0].HandlerCount);

        provider.Dispose();
        form.Dispose();
        Assert.Equal(0, people[1].HandlerCount);
    }

    [Fact]
    public void Binding_ReportsTheErrorInBindingComplete()
    {
        Person person = new();
        using Form form = new();
        TextBox box = new();
        form.Controls.Add(box);
        Binding binding = box.DataBindings.Add("Text", person, "Name", true, DataSourceUpdateMode.OnPropertyChanged);
        List<(BindingCompleteState, string?)> results = [];
        binding.BindingComplete += (s, e) => results.Add((e.BindingCompleteState, e.ErrorText));
        form.Show();
        results.Clear();
        box.Text = "";
        Assert.Contains((BindingCompleteState.DataError, "Required"), results);
    }

    [Fact]
    public void DataGridView_ShowsTheErrors()
    {
        BindingList<Person> people = [.. Enumerable.Range(0, 1000).Select(_ => new Person())];
        Form form = new() { ClientSize = new Size(300, 200) };
        DataGridView grid = new() { Dock = DockStyle.Fill, DataSource = people };
        form.Controls.Add(grid);
        form.Show();
        DoEvents();

        int painted = 0;
        grid.CellPainting += (s, e) => painted += e.RowIndex == 1 && e.ColumnIndex == 0 && e.ErrorText == "Bad" ? 1 : 0;
        people[1].SetErrors("Name", "Bad");
        DoEvents();
        Assert.Equal(1, painted);
        Assert.Equal("Bad", grid[0, 1].ErrorText);

        people[1].SetErrors("", "Bad row");
        Assert.Equal("Bad row", grid.Rows[1].ErrorText);

        for (int row = 0; row < 1000; row += 5)
        {
            grid.FirstDisplayedScrollingRowIndex = row;
            DoEvents();
        }

        Assert.InRange(people.Sum(p => p.HandlerCount), 1, 200);
        form.Dispose();
        Assert.Equal(0, people.Sum(p => p.HandlerCount));
    }
}
