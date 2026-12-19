// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The DataRepeater while it is designed: its item template is a part of it (the WinForms-NT designer's built-in
///  designers design both), and the repeater reports the size it gives its template.
/// </summary>
public class DataRepeaterDesignTimeTests : HeadlessTest
{
    /// <summary>A design-time site with the change service of a designer: it records what the components report.</summary>
    private sealed class DesignSite(IComponent component, string name) : ISite, IComponentChangeService
    {
        public List<(object Component, string Member, object? NewValue)> Changes { get; } = [];

        public IComponent Component => component;

        public IContainer? Container => null;

        public bool DesignMode => true;

        public string? Name { get; set; } = name;

        public object? GetService(Type serviceType) => serviceType == typeof(IComponentChangeService) ? this : null;

        public void OnComponentChanged(object component, MemberDescriptor? member, object? oldValue, object? newValue)
            => Changes.Add((component, member?.Name ?? "", newValue));

        public void OnComponentChanging(object component, MemberDescriptor? member)
        {
        }

        event ComponentEventHandler? IComponentChangeService.ComponentAdded { add { } remove { } }

        event ComponentEventHandler? IComponentChangeService.ComponentAdding { add { } remove { } }

        event ComponentChangedEventHandler? IComponentChangeService.ComponentChanged { add { } remove { } }

        event ComponentChangingEventHandler? IComponentChangeService.ComponentChanging { add { } remove { } }

        event ComponentEventHandler? IComponentChangeService.ComponentRemoved { add { } remove { } }

        event ComponentEventHandler? IComponentChangeService.ComponentRemoving { add { } remove { } }

        event ComponentRenameEventHandler? IComponentChangeService.ComponentRename { add { } remove { } }
    }

    private static (DataRepeater Repeater, DesignSite Site, Form Form) Designed()
    {
        DataRepeater repeater = new() { Bounds = new Rectangle(10, 10, 300, 200) };
        DesignSite site = new(repeater, "dataRepeater1");
        repeater.Site = site;
        repeater.BeginInit();
        repeater.ItemSize = new Size(200, 60);
        repeater.EndInit();
        Form form = new() { ClientSize = new Size(320, 220), FormBorderStyle = FormBorderStyle.None };
        form.Controls.Add(repeater);
        form.Show();
        DoEvents();
        site.Changes.Clear();
        return (repeater, site, form);
    }

    [Fact]
    public void TheTemplate_IsAPartOfTheRepeater()
    {
        (DataRepeater repeater, _, Form form) = Designed();
        using (form)
        {
            // What makes the template a part for the designer: an unsited child reached through a read-only property.
            DataRepeaterItem template = repeater.ItemTemplate;
            Assert.Same(repeater, template.Parent);
            Assert.Null(template.Site);
            Assert.False(typeof(DataRepeater).GetProperty(nameof(DataRepeater.ItemTemplate))!.CanWrite);
            Assert.Null(repeater.CurrentItem);
        }
    }

    [Fact]
    public void TheRepeater_ReportsTheSizeItGivesItsTemplate()
    {
        (DataRepeater repeater, DesignSite site, Form form) = Designed();
        using (form)
        {
            DataRepeaterItem template = repeater.ItemTemplate;
            int width = repeater.ClientSize.Width;

            // ItemSize (the property grid): the designer writes ItemTemplate.Size with it.
            repeater.ItemSize = new Size(200, 80);
            Assert.Equal([(template, "Size", new Size(width, 80))], site.Changes);

            // LayoutStyle (the smart tag): the template is now as wide as the items.
            site.Changes.Clear();
            repeater.LayoutStyle = DataRepeaterLayoutStyles.Horizontal;
            Assert.Equal([(template, "Size", new Size(200, repeater.ClientSize.Height))], site.Changes);

            // Not while the form loads, and not when the repeater itself is resized.
            site.Changes.Clear();
            repeater.BeginInit();
            repeater.ItemSize = new Size(120, 80);
            repeater.EndInit();
            repeater.Height += 20;
            Assert.Empty(site.Changes);
            Assert.Equal(new Size(120, repeater.ClientSize.Height), template.Size);
        }
    }
}
