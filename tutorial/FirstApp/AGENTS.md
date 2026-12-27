# Instructions for coding agents

This is a WinForms NT app: Windows Forms on Windows, macOS, Linux, Android, iOS and the browser, from the NuGet
package IceTeaGroup.WinForms-NT. Docs: https://winforms-nt.org (MCP: https://winforms-nt.org/mcp).

## Forms change through the designer's tools, never by editing the designer files

- A form's or user control's `.Designer.cs` (`InitializeComponent` and the control fields) and its `.resx` belong
  to the WinForms NT designer. Do not change them with your file editing tools, not even a one-line change: the
  designer writes them itself, and it overwrites a hand edit on its next save.
- Change forms with the `winforms-nt-designer` MCP server, which the WinForms NT designer extension (Visual Studio,
  VS Code, Rider) registers: `winforms_get_context` (the open form and the selection), `winforms_open_document`
  (open another form), `winforms_apply` (add, move, resize and delete controls, set properties, wire events, set the
  tab order, in one call), then `winforms_check`, `winforms_render` and `winforms_save`.
- If those tools are missing or answer that no designer is running, ask the user to open the form in the WinForms NT
  designer. Do not fall back to editing the `.Designer.cs`.
- Event handler bodies and the rest of a form's code go in its own `.cs` file (`MainForm.cs`): edit it normally.
- New forms, dialogs and user controls come from the item templates (`dotnet new winforms-nt-form -n Name`, run in
  the project folder); then change them in the designer.

## Running the app

The `winforms-nt` MCP server (`winforms-nt mcp`, registered in `.mcp.json`) launches the app, reads its control tree,
clicks, types and takes screenshots.
