// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ComboBoxTests : HeadlessTest
{
    private static readonly string[] s_fruits = ["Apple", "Apricot", "Banana", "Blueberry", "Cherry", "Grape", "Lemon", "Mango", "Orange", "Peach", "Pear", "Plum"];

    private static (Form Form, ComboBox Combo) Create(Action<ComboBox>? configure = null, Size? clientSize = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
            ClientSize = clientSize ?? new Size(220, 180),
        };

        ComboBox combo = new() { Location = new Point(10, 10), Width = 150 };
        combo.Items.AddRange(s_fruits);
        configure?.Invoke(combo);
        form.Controls.Add(combo);
        form.Show();
        combo.Focus();
        DoEvents();
        return (form, combo);
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    private static void Press(Form form, Keys keys) => W(form).KeyPress(keys);

    /// <summary>Clicks the center of an item of the open dropdown.</summary>
    private static void ClickDropDownItem(ComboBox combo, int index)
    {
        NTListPopup popup = combo.NTDropDownPopup!;
        Rectangle item = combo.NTList.GetItemRectangle(index);
        Point p = new(item.X + item.Width / 2 + 1, item.Y + item.Height / 2 + 1);
        WindowOf(popup).MouseMove(p.X, p.Y);
        WindowOf(popup).Click(p.X, p.Y);
    }

    /// <summary>Saves the form with its open popups, composed at their screen positions.</summary>
    private static void SnapshotWithPopups(Form form, string name, params Control[] popups)
    {
        DoEvents();
        Rectangle area = form.Bounds;
        foreach (Control popup in popups)
        {
            area = Rectangle.Union(area, popup.Bounds);
        }

        area.Inflate(4, 4);
        using Bitmap bitmap = new(area.Width, area.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Magenta);
            foreach (Control c in (Control[])[form, .. popups])
            {
                Bitmap surface = WindowOf(c).Surface!;
                g.DrawImageUnscaled(surface, c.Left - area.Left, c.Top - area.Top);
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Layout and painting
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DefaultMetrics_MatchWindows()
    {
        (Form form, ComboBox combo) = Create();
        using (form)
        {
            Assert.Equal(23, combo.Height);
            Assert.Equal(23, combo.PreferredHeight);
            Assert.Equal(15, combo.ItemHeight);
            Assert.Equal(new Size(150, 23), combo.ClientSize);

            // The height of a drop-down combo box cannot be changed.
            combo.Height = 40;
            Assert.Equal(23, combo.Height);
        }
    }

    [Fact]
    public void Snapshots_Light_Dark_AndOpen()
    {
        foreach (bool dark in (bool[])[false, true])
        {
            if (dark)
            {
                Application.SetColorMode(SystemColorMode.Dark);
            }

            try
            {
                Form form = new()
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(40, 40),
                    ClientSize = new Size(360, 200),
                };

                ComboBox dropDown = new() { Location = new Point(10, 10), Width = 150 };
                ComboBox dropDownList = new() { Location = new Point(10, 45), Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
                ComboBox simple = new() { Location = new Point(190, 10), Size = new Size(150, 150), DropDownStyle = ComboBoxStyle.Simple };
                ComboBox flat = new() { Location = new Point(10, 80), Width = 150, FlatStyle = FlatStyle.Flat };
                ComboBox disabled = new() { Location = new Point(10, 115), Width = 150, Enabled = false };
                foreach (ComboBox c in (ComboBox[])[dropDown, dropDownList, simple, flat, disabled])
                {
                    c.Items.AddRange(s_fruits);
                    form.Controls.Add(c);
                }

                using (form)
                {
                    form.Show();
                    dropDown.SelectedIndex = 2;
                    dropDownList.SelectedIndex = 4;
                    simple.SelectedIndex = 1;
                    flat.SelectedIndex = 0;
                    disabled.SelectedIndex = 3;
                    dropDownList.Focus();
                    DoEvents();
                    string mode = dark ? "Dark" : "Light";
                    Snapshot(form, $"ComboBox_{mode}");

                    dropDownList.DroppedDown = true;
                    Point hot = dropDownList.NTList.GetItemRectangle(6).Location;
                    WindowOf(dropDownList.NTDropDownPopup!).MouseMove(hot.X + 10, hot.Y + 5);
                    SnapshotWithPopups(form, $"ComboBox_{mode}_Open", dropDownList.NTDropDownPopup!);
                    dropDownList.DroppedDown = false;
                }
            }
            finally
            {
                Application.SetColorMode(SystemColorMode.Classic);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drop down
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DropDown_ClickItem_RaisesEventsInOrder()
    {
        (Form form, ComboBox combo) = Create(c =>
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FormattingEnabled = true;
        });
        using (form)
        {
            List<string> events = [];
            combo.DropDown += (s, e) => events.Add("DropDown");
            combo.DropDownClosed += (s, e) => events.Add("DropDownClosed");
            combo.SelectedIndexChanged += (s, e) => events.Add($"SelectedIndexChanged {combo.SelectedIndex}");
            combo.SelectionChangeCommitted += (s, e) => events.Add($"SelectionChangeCommitted {combo.SelectedIndex}");
            combo.TextChanged += (s, e) => events.Add($"TextChanged {combo.Text}");

            // A click on the field drops the list down.
            W(form).Click(combo.Left + 20, combo.Top + 10);
            Assert.True(combo.DroppedDown);
            NTListPopup popup = combo.NTDropDownPopup!;
            Assert.True(popup.Visible);
            // MaxDropDownItems rows (taller than ItemHeight in the windows11 themes: DropDownList_Rows_HaveTheRoomOfTheTheme).
            Assert.Equal(new Rectangle(combo.PointToScreen(new Point(0, combo.Height)), new Size(150, 8 * combo.NTList.ItemHeight + 2)), popup.Bounds);
            Assert.Equal(["DropDown"], events);

            ClickDropDownItem(combo, 3);
            Assert.False(combo.DroppedDown);
            Assert.False(popup.Visible);
            Assert.Equal(3, combo.SelectedIndex);
            Assert.Equal("Blueberry", combo.Text);
            Assert.Equal(
                ["DropDown", "SelectionChangeCommitted 3", "SelectedIndexChanged 3", "DropDownClosed", "TextChanged Blueberry"],
                events);
        }
    }

    [Fact]
    public void DropDown_Keyboard_F4_AltDown_Escape_Enter()
    {
        (Form form, ComboBox combo) = Create(c => c.DropDownStyle = ComboBoxStyle.DropDownList);
        using (form)
        {
            combo.SelectedIndex = 1;
            int changes = 0;
            int commits = 0;
            combo.SelectedIndexChanged += (s, e) => changes++;
            combo.SelectionChangeCommitted += (s, e) => commits++;

            Press(form, Keys.F4);
            Assert.True(combo.DroppedDown);
            Press(form, Keys.Escape);
            Assert.False(combo.DroppedDown);

            Press(form, Keys.Down | Keys.Alt);
            Assert.True(combo.DroppedDown);

            // Arrows move the selection of the open list (SelectedIndexChanged, no commit yet).
            Press(form, Keys.Down);
            Press(form, Keys.Down);
            Assert.Equal(3, combo.SelectedIndex);
            Assert.Equal(2, changes);
            Assert.Equal(0, commits);

            // Hovering does not change the selection that is kept when the list is cancelled.
            Press(form, Keys.Return);
            Assert.False(combo.DroppedDown);
            Assert.Equal(3, combo.SelectedIndex);
            Assert.Equal(1, commits);
            Assert.Equal(2, changes);
        }
    }

    /// <summary>
    ///  The rows of the drop-down list of the Windows 11 themes have room above and below the text
    ///  (Menu.Fluent.ListItemPadding: the 15 pixels of Segoe UI 9 pt alone looked cramped), and the list still shows
    ///  MaxDropDownItems rows; ItemHeight stays the height of the text (CB_GETITEMHEIGHT), and the other themes and the
    ///  Simple style keep rows of the text's height.
    /// </summary>
    [Theory]
    [InlineData("windows11-light", 4)]
    [InlineData("windows11-dark", 4)]
    [InlineData("classic", 0)]
    public void DropDownList_Rows_HaveTheRoomOfTheTheme(string theme, int padding)
    {
        Application.SetTheme(theme);
        (Form form, ComboBox combo) = Create(c => c.DropDownStyle = ComboBoxStyle.DropDownList);
        using (form)
        {
            int text = ListBox.NTGetTextMetricHeight(combo.Font);
            Assert.Equal(text, combo.ItemHeight);
            combo.DroppedDown = true;
            DoEvents();
            Rectangle first = combo.NTList.GetItemRectangle(0);
            Rectangle second = combo.NTList.GetItemRectangle(1);
            Assert.Equal(text + (2 * padding), first.Height);
            Assert.Equal(first.Bottom, second.Top);
            Assert.Equal(text, combo.ItemHeight);
            Assert.Equal((combo.MaxDropDownItems * first.Height) + 2, combo.NTDropDownPopup!.Height);
            combo.DroppedDown = false;
        }

        (Form simpleForm, ComboBox simple) = Create(c => c.DropDownStyle = ComboBoxStyle.Simple, new Size(220, 260));
        using (simpleForm)
        {
            Assert.Equal(ListBox.NTGetTextMetricHeight(simple.Font), simple.NTList.GetItemRectangle(0).Height);
        }
    }

    [Fact]
    public void DropDown_HoverThenClickOutside_KeepsTheSelection()
    {
        (Form form, ComboBox combo) = Create(c => c.DropDownStyle = ComboBoxStyle.DropDownList);
        using (form)
        {
            combo.SelectedIndex = 0;
            combo.DroppedDown = true;
            NTListPopup popup = combo.NTDropDownPopup!;
            Rectangle item = combo.NTList.GetItemRectangle(5);
            WindowOf(popup).MouseMove(item.X + 10, item.Y + 5);
            Assert.Equal(5, combo.NTList.CurrentSelection);

            // A click outside closes the list and is swallowed.
            int formClicks = 0;
            form.MouseDown += (s, e) => formClicks++;
            W(form).Click(200, 170);
            Assert.False(combo.DroppedDown);
            Assert.Equal(0, formClicks);
            Assert.Equal(0, combo.SelectedIndex);
        }
    }

    [Fact]
    public void ClosedCombo_ArrowsAndTypeAhead_CommitEachChange()
    {
        (Form form, ComboBox combo) = Create(c => c.DropDownStyle = ComboBoxStyle.DropDownList);
        using (form)
        {
            List<string> events = [];
            combo.SelectedIndexChanged += (s, e) => events.Add($"sel {combo.SelectedIndex}");
            combo.SelectionChangeCommitted += (s, e) => events.Add($"commit {combo.SelectedIndex}");

            Press(form, Keys.Down);
            Assert.Equal(0, combo.SelectedIndex);
            Press(form, Keys.Down);
            Assert.Equal(1, combo.SelectedIndex);
            Assert.Equal(["commit 0", "sel 0", "commit 1", "sel 1"], events);

            W(form).Type("c");
            Assert.Equal("Cherry", combo.Text);

            // Characters typed quickly search together; repeating a character cycles through its items.
            combo.NTList.ResetSearch();
            W(form).Type("pl");
            Assert.Equal("Plum", combo.Text);
            combo.NTList.ResetSearch();
            W(form).Type("pp");
            Assert.Equal("Pear", combo.Text);
            Press(form, Keys.End);
            Assert.Equal("Plum", combo.Text);
            Press(form, Keys.Home);
            Assert.Equal("Apple", combo.Text);
        }
    }

    [Fact]
    public void MaxDropDownItems_And_DropDownWidth()
    {
        (Form form, ComboBox combo) = Create(c =>
        {
            c.MaxDropDownItems = 4;
            c.DropDownWidth = 200;
        });
        using (form)
        {
            combo.DroppedDown = true;
            NTListPopup popup = combo.NTDropDownPopup!;
            Assert.Equal(new Size(200, 4 * combo.NTList.ItemHeight + 2), popup.Size);
            Assert.True(combo.NTList.VScrollShown);
            combo.DroppedDown = false;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Edit field
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Typing_RaisesTextUpdateAndTextChanged_AndClearsTheSelection()
    {
        (Form form, ComboBox combo) = Create();
        using (form)
        {
            combo.SelectedIndex = 2;
            Assert.Equal("Banana", combo.Text);
            Assert.Equal(6, combo.SelectionLength);

            List<string> events = [];
            combo.TextUpdate += (s, e) => events.Add($"TextUpdate {combo.Text}");
            combo.TextChanged += (s, e) => events.Add($"TextChanged {combo.Text}");
            combo.SelectedIndexChanged += (s, e) => events.Add("SelectedIndexChanged");

            W(form).Type("Ch");
            Assert.Equal("Ch", combo.Text);
            Assert.Equal(-1, combo.SelectedIndex);
            Assert.Equal(["TextUpdate C", "TextChanged C", "TextUpdate Ch", "TextChanged Ch"], events);

            // Dropping the list down selects the item that starts with the text and puts it in the edit field.
            Press(form, Keys.F4);
            Assert.Equal(4, combo.SelectedIndex);
            Assert.Equal("Cherry", combo.Text);
            Press(form, Keys.Return);
            Assert.False(combo.DroppedDown);
        }
    }

    [Fact]
    public void EditApi_SelectionAndSelectedText()
    {
        (Form form, ComboBox combo) = Create();
        using (form)
        {
            combo.Text = "Hello world";
            combo.Select(6, 5);
            Assert.Equal(6, combo.SelectionStart);
            Assert.Equal(5, combo.SelectionLength);
            Assert.Equal("world", combo.SelectedText);
            combo.SelectedText = "there";
            Assert.Equal("Hello there", combo.Text);
            combo.SelectAll();
            Assert.Equal(11, combo.SelectionLength);

            // Selecting an item puts its text in the edit field.
            combo.SelectedItem = "Mango";
            Assert.Equal("Mango", combo.Text);
            Assert.Equal(7, combo.SelectedIndex);
        }
    }

    [Fact]
    public void Simple_ListBelowTheEdit_ClickSelects()
    {
        (Form form, ComboBox combo) = Create(c =>
        {
            c.DropDownStyle = ComboBoxStyle.Simple;
            c.Height = 140;
        });
        using (form)
        {
            Assert.Equal(140, combo.Height);
            int changes = 0;
            combo.SelectedIndexChanged += (s, e) => changes++;
            Rectangle item = combo.NTList.GetItemRectangle(2);
            W(form).Click(combo.Left + 1 + item.X + 20, combo.Top + 23 + 1 + item.Y + 5);
            Assert.Equal(2, combo.SelectedIndex);
            Assert.Equal("Banana", combo.Text);
            Assert.Equal(1, changes);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // AutoComplete
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void AutoComplete_SuggestAppend_ListItems()
    {
        (Form form, ComboBox combo) = Create(c =>
        {
            c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            c.AutoCompleteSource = AutoCompleteSource.ListItems;
        });
        using (form)
        {
            combo.Text = string.Empty;
            W(form).Type("b");

            // Append: the rest of the first match is appended and selected.
            // The typed characters keep their case.
            Assert.Equal("banana", combo.Text);
            Assert.Equal(1, combo.SelectionStart);
            Assert.Equal(5, combo.SelectionLength);

            // Suggest: the matching items are listed below the combo box.
            NTAutoComplete autoComplete = combo.NTAutoComplete!;
            Assert.True(autoComplete.IsOpen);
            Assert.Equal(2, autoComplete.List!.Count);
            SnapshotWithPopups(form, "ComboBox_AutoComplete", autoComplete.Popup!);

            W(form).Type("l");
            Assert.Equal("blueberry", combo.Text);
            Assert.Equal(1, autoComplete.List.Count);
            Assert.True(autoComplete.IsOpen);

            // Enter accepts the text: it matches an item, which gets selected.
            Press(form, Keys.Return);
            Assert.False(autoComplete.IsOpen);
            Assert.Equal(3, combo.SelectedIndex);
            Assert.Equal("Blueberry", combo.Text);
        }
    }

    [Fact]
    public void AutoComplete_TextBox_SuggestCustomSource()
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
            ClientSize = new Size(220, 180),
        };

        TextBox box = new() { Location = new Point(10, 10), Width = 150 };
        box.AutoCompleteCustomSource.AddRange(["Seattle", "San Francisco", "San Diego", "Sacramento", "Boston"]);
        box.AutoCompleteMode = AutoCompleteMode.Suggest;
        box.AutoCompleteSource = AutoCompleteSource.CustomSource;
        form.Controls.Add(box);
        using (form)
        {
            form.Show();
            box.Focus();
            DoEvents();

            W(form).Type("Sa");
            NTAutoComplete autoComplete = box.NTAutoComplete!;
            Assert.True(autoComplete.IsOpen);
            Assert.Equal(["Sacramento", "San Diego", "San Francisco"], Enumerable.Range(0, autoComplete.List!.Count).Select(autoComplete.List.GetText));
            Assert.Equal("Sa", box.Text);

            Press(form, Keys.Down);
            Press(form, Keys.Down);
            Assert.Equal("San Diego", box.Text);
            Press(form, Keys.Escape);
            Assert.False(autoComplete.IsOpen);
            Assert.Equal("Sa", box.Text);

            W(form).Type("n F");
            Assert.True(autoComplete.IsOpen);
            Rectangle item = autoComplete.List.GetItemRectangle(0);
            WindowOf(autoComplete.Popup!).Click(item.X + 10, item.Y + 6);
            Assert.Equal("San Francisco", box.Text);
            Assert.False(autoComplete.IsOpen);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Data binding and owner draw
    // ---------------------------------------------------------------------------------------------------------

    private sealed record Country(string Name, string Code);

    [Fact]
    public void DataSource_DisplayAndValueMembers()
    {
        List<Country> countries = [new("France", "FR"), new("Italy", "IT"), new("Spain", "ES")];
        (Form form, ComboBox combo) = Create(c =>
        {
            c.Items.Clear();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.DisplayMember = nameof(Country.Name);
            c.ValueMember = nameof(Country.Code);
            c.DataSource = countries;
        });
        using (form)
        {
            Assert.Equal(3, combo.Items.Count);
            Assert.Equal(0, combo.SelectedIndex);
            Assert.Equal("France", combo.Text);
            combo.SelectedValue = "ES";
            Assert.Equal("Spain", combo.Text);
            Assert.Equal(2, form.BindingContext![countries].Position);

            Press(form, Keys.Up);
            Assert.Equal("IT", combo.SelectedValue);
            Assert.Equal(1, form.BindingContext![countries].Position);
        }
    }

    [Fact]
    public void OwnerDrawFixed_DrawsEditAndListItems()
    {
        List<(int Index, DrawItemState State)> drawn = [];
        (Form form, ComboBox combo) = Create(c =>
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.DrawMode = DrawMode.OwnerDrawFixed;
            c.ItemHeight = 20;
            c.DrawItem += (s, e) =>
            {
                drawn.Add((e.Index, e.State));
                e.DrawBackground();
                if (e.Index >= 0)
                {
                    using SolidBrush swatch = new(Color.FromArgb(40 * (e.Index % 6), 120, 200));
                    e.Graphics.FillRectangle(swatch, e.Bounds.X + 2, e.Bounds.Y + 2, 14, e.Bounds.Height - 4);
                    TextRenderer.DrawText(e.Graphics, c.Items[e.Index].ToString(), e.Font, new Point(e.Bounds.X + 20, e.Bounds.Y + 2), e.ForeColor);
                }

                e.DrawFocusRectangle();
            };
        });
        using (form)
        {
            combo.SelectedIndex = 1;
            Assert.Equal(20, combo.ItemHeight);
            Assert.Equal(20 + 6, combo.Height);
            drawn.Clear();
            combo.DroppedDown = true;
            SnapshotWithPopups(form, "ComboBox_OwnerDraw", combo.NTDropDownPopup!);
            Assert.Contains(drawn, d => d.Index == 1 && (d.State & DrawItemState.ComboBoxEdit) != 0);
            Assert.Contains(drawn, d => d.Index == 1 && (d.State & DrawItemState.Selected) != 0 && (d.State & DrawItemState.ComboBoxEdit) == 0);
            Assert.Contains(drawn, d => d.Index == 5);
        }
    }
    [Theory]
    [InlineData(Keys.Down)]
    [InlineData(Keys.Up)]
    [InlineData(Keys.End)]
    public void DropDownList_ArrowKeyWhileClosed_RepaintsTheNewSelection(Keys key)
    {
        // The selection changed but nothing repainted: the text is read from the selection, so UpdateText set it to
        // what it already was and WindowText's repaint did not run. What is presented must be what a repaint draws.
        (Form form, ComboBox combo) = Create(c =>
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.SelectedIndex = 2;
        });
        using (form)
        {
            int invalidated = 0;
            combo.Invalidated += (_, _) => invalidated++;
            Press(form, key);
            DoEvents();
            Assert.NotEqual(2, combo.SelectedIndex);
            Assert.True(invalidated > 0);

            Rectangle area = combo.Bounds;
            using Bitmap shown = new(Snapshot(form, $"combobox-arrow-{key}-shown"));
            form.Invalidate(invalidateChildren: true);
            using Bitmap repainted = new(Snapshot(form, $"combobox-arrow-{key}-repainted"));
            for (int y = area.Top; y < area.Bottom; y++)
            {
                for (int x = area.Left; x < area.Right; x++)
                {
                    Assert.True(shown.GetPixel(x, y) == repainted.GetPixel(x, y), $"The pixel {x},{y} was not repainted.");
                }
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Insert_BeforeTheSelectedItem_KeepsItSelected(bool withHandle)
    {
        using ComboBox combo = new();
        combo.Items.AddRange(["one", "two", "three"]);
        if (withHandle)
        {
            Assert.NotEqual(IntPtr.Zero, combo.Handle);
        }

        combo.SelectedIndex = 1;

        combo.Items.Insert(1, "at");
        Assert.Equal((2, "two", "two"), (combo.SelectedIndex, combo.SelectedItem, combo.Text));

        combo.Items.Insert(0, "before");
        Assert.Equal((3, "two", "two"), (combo.SelectedIndex, combo.SelectedItem, combo.Text));

        combo.Items.Insert(4, "after");
        Assert.Equal((3, "two", "two"), (combo.SelectedIndex, combo.SelectedItem, combo.Text));
    }

    /// <summary>
    ///  An owner-drawn combo box has the height of the others in the .NET 11 style (dotnet/winforms#15538). An item
    ///  height of the application still sets the height.
    /// </summary>
    [Theory]
    [InlineData(DrawMode.OwnerDrawFixed)]
    [InlineData(DrawMode.OwnerDrawVariable)]
    public void OwnerDraw_HasTheHeightOfTheOthers_InTheModernStyle(DrawMode drawMode)
    {
        using Form form = new() { VisualStylesMode = VisualStylesMode.Net11 };
        ComboBox normal = new();
        ComboBox ownerDrawn = new() { DrawMode = drawMode };
        ComboBox tall = new() { DrawMode = drawMode, ItemHeight = 40 };
        form.Controls.AddRange([normal, ownerDrawn, tall]);
        form.Show();

        Assert.Equal(normal.Height, ownerDrawn.Height);
        Assert.Equal(40 + (2 * SystemInformation.FixedFrameBorderSize.Height), tall.Height);
    }
}
