// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection.Metadata;
using System.Windows.Forms.Markup;

[assembly: MetadataUpdateHandler(typeof(MarkupHotReload))]

namespace System.Windows.Forms.Markup;

/// <summary>
///  WinForms NT: a form or user control whose content is written in fluent markup in <see cref="Build"/>, which hot
///  reload (<c>dotnet watch</c>, Visual Studio's and Rider's Hot Reload) calls again after a code change, so the change
///  shows without restarting the application.
/// </summary>
/// <example>
///  <code>
///  sealed class MainForm : Form, IMarkupView
///  {
///      public MainForm() =&gt; Build();
///
///      public void Build() =&gt; this.DataContext(_customer).Children(
///          new TextBox().Bind((Customer c) =&gt; c.Name), ...);
///  }
///  </code>
/// </example>
public interface IMarkupView
{
    /// <summary>Creates the content: the child controls, their bindings and handlers.</summary>
    void Build();
}

/// <summary>
///  WinForms NT: hot reload of the views written in fluent markup. After a code change is applied to the running
///  application, every shown <see cref="IMarkupView"/> is rebuilt: its child controls are disposed and
///  <see cref="IMarkupView.Build"/> runs again on the UI thread, so a change to the layout, a style or a handler shows
///  at once. The data (the view model) stays: bindings connect to it again.
/// </summary>
public static class MarkupHotReload
{
    /// <summary>Whether hot reload can apply code changes to this process (a debug build run by a tool that supports it).</summary>
    public static bool IsSupported => MetadataUpdater.IsSupported;

    /// <summary>
    ///  Raised on the UI thread after a code change was applied and the views were rebuilt; the changed types, or null
    ///  when the runtime does not say.
    /// </summary>
    public static event Action<Type[]?>? Updated;

    /// <summary>Rebuilds a view now: disposes its child controls and runs <see cref="IMarkupView.Build"/> again. A form keeps its size and place.</summary>
    public static void Rebuild(Control view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view is not IMarkupView markup)
        {
            throw new ArgumentException($"{view.GetType().Name} is not an IMarkupView.", nameof(view));
        }

        Rectangle bounds = view.Bounds;
        view.SuspendLayout();
        try
        {
            for (int i = view.Controls.Count - 1; i >= 0; i--)
            {
                view.Controls[i].Dispose();
            }

            markup.Build();
            if (view is Form)
            {
                view.Bounds = bounds;
            }
        }
        finally
        {
            view.ResumeLayout(performLayout: true);
        }

        view.Invalidate(invalidateChildren: true);
    }

    /// <summary>The shown views to rebuild: the outermost <see cref="IMarkupView"/> of each branch of the open forms.</summary>
    internal static List<Control> ShownViews()
    {
        List<Control> views = [];
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
        {
            Collect(form, views);
        }

        return views;

        static void Collect(Control control, List<Control> views)
        {
            if (control is IMarkupView)
            {
                views.Add(control);
                return;
            }

            foreach (Control child in control.Controls)
            {
                Collect(child, views);
            }
        }
    }

    /// <summary>Called by the runtime before <see cref="UpdateApplication"/>: nothing is cached.</summary>
    internal static void ClearCache(Type[]? types)
    {
    }

    /// <summary>Called by the runtime after a code change was applied (on a thread of its own).</summary>
    internal static void UpdateApplication(Type[]? types)
    {
        Form? any = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.IsHandleCreated && !f.IsDisposed);
        if (any is null)
        {
            return;
        }

        if (any.InvokeRequired)
        {
            any.BeginInvoke(() => Apply(types));
        }
        else
        {
            Apply(types);
        }
    }

    internal static void Apply(Type[]? types)
    {
        foreach (Control view in ShownViews())
        {
            try
            {
                Rebuild(view);
            }
            catch (Exception e) when (!e.IsCriticalException())
            {
                // A half-typed change must not end the application: the next change rebuilds again.
                Diagnostics.Debug.WriteLine($"Hot reload: rebuilding {view.GetType().Name} failed: {e}");
                Console.Error.WriteLine($"Hot reload: rebuilding {view.GetType().Name} failed: {e.Message}");
            }
        }

        Updated?.Invoke(types);
    }
}
