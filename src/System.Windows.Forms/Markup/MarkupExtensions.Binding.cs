using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Markup;

// Bindings to the data context (Control.DataContext, inherited from the parent as in WPF and MAUI): a container gets a
// data context (.DataContext(customer), generated) and the controls inside bind to paths in it
// (.Bind(nameof(Customer.Name))). The bindings are Windows Forms bindings (Control.DataBindings), (re)created when the
// control's data context changes (DataContextChanged: set on it or on an ancestor; BindingContextChanged: a new parent).
// .Bind(..., source: x) binds to x instead.

public static partial class MarkupExtensions
{
    private sealed class MarkupBinding
    {
        public required string Property;
        public required string Path;
        public object? Source;
        public Func<object?, object?>? Convert;
        public Func<object?, object?>? ConvertBack;
        public string? Format;
        public DataSourceUpdateMode Mode;
        public Binding? Applied;
    }

    private static readonly ConditionalWeakTable<Control, List<MarkupBinding>> s_bindings = new();

    private static List<MarkupBinding> Bindings(Control control)
    {
        if (!s_bindings.TryGetValue(control, out List<MarkupBinding>? bindings))
        {
            bindings = [];
            s_bindings.Add(control, bindings);
            control.DataContextChanged += static (sender, _) => Rebind((Control)sender!);
            // A new parent (of the control or of an ancestor) changes the inherited data context without
            // DataContextChanged; Windows Forms raises BindingContextChanged down the tree then.
            control.BindingContextChanged += static (sender, _) => Rebind((Control)sender!);
        }

        return bindings;
    }

    /// <summary>
    ///  Binds the property <paramref name="property"/> of the control to <paramref name="path"/> (a property of the
    ///  data context, <see cref="Control.DataContext"/>, or of <paramref name="source"/>; "Customer.Name" navigates). <paramref name="convert"/> converts
    ///  the source value for the control and <paramref name="convertBack"/> the control's value for the source;
    ///  <paramref name="format"/> is a format string (<c>"{0:C2}"</c> or <c>"C2"</c>).
    /// </summary>
    public static T Bind<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T control, string property, string path, object? source = null,
        Func<object?, object?>? convert = null, Func<object?, object?>? convertBack = null, string? format = null,
        DataSourceUpdateMode mode = DataSourceUpdateMode.OnPropertyChanged) where T : Control
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(path);
        List<MarkupBinding> bindings = Bindings(control);
        bindings.RemoveAll(b =>
        {
            if (!string.Equals(b.Property, property, StringComparison.OrdinalIgnoreCase))
                return false;
            if (b.Applied is not null)
                control.DataBindings.Remove(b.Applied);
            return true;
        });
        bindings.Add(new MarkupBinding
        {
            Property = property, Path = path, Source = source, Convert = convert, ConvertBack = convertBack,
            Format = format, Mode = mode,
        });
        Rebind(control);
        return control;
    }

    /// <summary>
    ///  Binds the default property of the control (<see cref="DefaultBindingPropertyAttribute"/>: Text, Checked or
    ///  CheckState, Value, DataSource...; else <see cref="Control.Text"/>) to <paramref name="path"/>.
    /// </summary>
    public static T Bind<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T control, string path, Func<object?, object?>? convert = null,
        Func<object?, object?>? convertBack = null, object? source = null, string? format = null,
        DataSourceUpdateMode mode = DataSourceUpdateMode.OnPropertyChanged) where T : Control
        => control.Bind(DefaultBindingProperty(control.GetType()), path, source, convert, convertBack, format, mode);

    /// <summary>Binds <see cref="ButtonBase.Command"/> to <paramref name="path"/> (an <see cref="Input.ICommand"/>), and its parameter.</summary>
    public static T BindCommand<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T button, string path, object? parameter = null, object? source = null) where T : ButtonBase
    {
        if (parameter is not null)
            button.CommandParameter = parameter;
        return button.Bind(nameof(ButtonBase.Command), path, source, mode: DataSourceUpdateMode.Never);
    }

    /// <summary>The property <see cref="Bind{T}(T, string, Func{object?, object?}?, Func{object?, object?}?, object?, string?, DataSourceUpdateMode)"/> binds on <paramref name="type"/>.</summary>
    public static string DefaultBindingProperty(Type type)
    {
        // The attribute itself, not TypeDescriptor.GetAttributes: that builds every attribute of the type, and
        // ToolboxItemAttribute throws when designer support is off (trimmed and Native AOT applications).
        string? name = Reflection.CustomAttributeExtensions.GetCustomAttribute<DefaultBindingPropertyAttribute>(type, inherit: true) is { Name: { Length: > 0 } n } ? n : null;
        return name ?? type switch
        {
            _ when typeof(NumericUpDown).IsAssignableFrom(type) || typeof(TrackBar).IsAssignableFrom(type)
                || typeof(ProgressBar).IsAssignableFrom(type) || typeof(DateTimePicker).IsAssignableFrom(type)
                || typeof(ScrollBar).IsAssignableFrom(type) => "Value",
            _ when typeof(ListControl).IsAssignableFrom(type) => nameof(ListControl.SelectedValue),
            _ when typeof(DataGridView).IsAssignableFrom(type) => nameof(DataGridView.DataSource),
            _ when typeof(PictureBox).IsAssignableFrom(type) => nameof(PictureBox.Image),
            _ when typeof(MonthCalendar).IsAssignableFrom(type) => nameof(MonthCalendar.SelectionStart),
            _ => nameof(Control.Text),
        };
    }

    private static void Rebind(Control control)
    {
        if (!s_bindings.TryGetValue(control, out List<MarkupBinding>? bindings))
            return;

        foreach (MarkupBinding binding in bindings)
        {
            object? source = binding.Source ?? control.DataContext;

            if (binding.Applied is { } applied)
            {
                if (ReferenceEquals(applied.DataSource, source))
                    continue;
                control.DataBindings.Remove(applied);
                binding.Applied = null;
            }

            if (source is null)
                continue;

            var created = new Binding(binding.Property, source, binding.Path, formattingEnabled: true, binding.Mode);
            if (binding.Format is { } format && !format.Contains('{'))
                created.FormatString = format;
            if (binding.Convert is { } convert)
                created.Format += (_, e) => e.Value = convert(e.Value);
            if (binding.ConvertBack is { } convertBack)
                created.Parse += (_, e) => e.Value = convertBack(e.Value);
            if (binding.Format is { } composite && composite.Contains('{'))
                created.Format += (_, e) => e.Value = string.Format(Globalization.CultureInfo.CurrentCulture, composite, e.Value);

            // Set first: adding a binding can raise BindingContextChanged, which comes back here.
            binding.Applied = created;
            control.DataBindings.Add(created);
        }
    }
}
