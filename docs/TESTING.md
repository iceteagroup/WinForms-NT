# UI tests of your application

`System.Windows.Forms.Testing.HeadlessApp` runs your forms on the headless platform: no display, no window manager,
the same pixels on every machine, in any test framework. Input goes through the window as the platform delivers it
(a mouse down and up at the middle of a control; key down, text and key up), so handlers, focus, validation and painting
run as they do for a user.

```csharp
using System.Windows.Forms.Testing;

[Fact]
public void GreetsTheUser()
{
    using var app = HeadlessApp.Start();          // a 1280 x 800 screen, reduced motion, English texts
    var form = app.Show(new MainForm());
    app.Type("nameBox", "Linus");                 // focuses the control, types a key at a time
    app.Click("okButton");                        // or app.Click(control), app.Click(toolStripItem)
    Assert.Equal("Hello, Linus", app.Find<Label>("status").Text);
    app.Press("Ctrl+S");                          // keys on the focused control of the active form
    app.WaitUntil(() => form.IsSaved);            // runs timers and async continuations until true
    app.Screenshot(form, "main.png");             // the last painted frame
}
```

| Member | What it does |
| --- | --- |
| `Start(screenSize)` | Starts the headless platform on the calling thread (the UI thread from then on). |
| `Show(form)` | Shows a form, lays it out and paints it. |
| `Find(name)`, `Find<T>(name)` | A control of an open form by `Name` (the newest form first). |
| `Click`, `DoubleClick` | Mouse input at the middle of a control (or at a client point). |
| `Type(control, text)`, `Press(keys)` | Keyboard input: text a key at a time; keys such as `Enter`, `Alt+F4`, `Shift+Tab`. |
| `DoEvents()`, `WaitUntil(condition, timeout)` | Runs pending work: input, layout, timers, `BeginInvoke`, painting. |
| `Screenshot(form)` | The form's last painted frame as a `Bitmap`. |
| `Platform` | The `HeadlessPlatform`: screen size, clipboard, cursor, preferences. |

An exception a handler throws on the UI thread is thrown again by the call that ran it, so the test fails with it.

WinForms NT has one UI thread per process: one `HeadlessApp` at a time, and the UI tests of an assembly run one after
the other (xUnit: `[assembly: CollectionBehavior(DisableTestParallelization = true)]`).

The accessibility audit fits the same tests:

```csharp
Assert.Empty(System.Windows.Forms.Automation.AccessibilityAudit.Run(form)
    .Where(i => i.Severity == System.Windows.Forms.Automation.AccessibilitySeverity.Error));
```
