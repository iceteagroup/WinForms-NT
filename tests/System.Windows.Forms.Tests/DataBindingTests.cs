// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Tests;

public class DataBindingTests : HeadlessTest
{
    private sealed class Model : INotifyPropertyChanged
    {
        private int _first = 42;
        private int _second = 18;
        private bool _shown = true;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int First
        {
            get => _first;
            set
            {
                _first = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(First)));
            }
        }

        public int Second
        {
            get => _second;
            set
            {
                _second = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Second)));
            }
        }

        public bool Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shown)));
            }
        }
    }

    [Fact]
    public void Binding_OfControlNotCreatedYet_KeepsItsValueUntilItIsCreated()
    {
        Model model = new();
        using Form form = new();
        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage shownPage = new();
        TabPage otherPage = new();
        NumericUpDown shown = new();
        NumericUpDown other = new() { Minimum = 8, Value = 10 };
        shown.DataBindings.Add("Value", model, nameof(Model.First), false, DataSourceUpdateMode.OnPropertyChanged);
        other.DataBindings.Add("Value", model, nameof(Model.Second), false, DataSourceUpdateMode.OnPropertyChanged);
        shownPage.Controls.Add(shown);
        otherPage.Controls.Add(other);
        tabs.TabPages.Add(shownPage);
        tabs.TabPages.Add(otherPage);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();
        Assert.False(other.Created);

        // Null was pushed to the other control: 0 is below its Minimum.
        shown.Value = 43;
        Assert.Equal(43, model.First);
        Assert.Equal(10, other.Value);

        model.Second = 20;
        Assert.Equal(10, other.Value);

        tabs.SelectedTab = otherPage;
        DoEvents();
        Assert.Equal(20, other.Value);

        other.Value = 21;
        Assert.Equal(21, model.Second);
    }

    [Fact]
    public void BindingOfVisible_OnPageNotShownYet_WorksOnceThePageIsShown()
    {
        Model model = new();
        using Form form = new();
        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage otherPage = new();
        NumericUpDown first = new();
        Label label = new() { Text = "Label" };
        first.DataBindings.Add("Value", model, nameof(Model.First), false, DataSourceUpdateMode.OnPropertyChanged);
        label.DataBindings.Add("Visible", model, nameof(Model.Shown));
        otherPage.Controls.Add(label);
        tabs.TabPages.Add(new TabPage { Controls = { first } });
        tabs.TabPages.Add(otherPage);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();

        // Null pushed to Visible hid the label for good: a hidden control is never created, so its binding never started.
        first.Value = 43;
        tabs.SelectedTab = otherPage;
        DoEvents();
        Assert.True(label.Visible);

        model.Shown = false;
        Assert.False(label.Visible);
        model.Shown = true;
        Assert.True(label.Visible);
    }
}
