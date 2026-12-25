// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Input;

namespace System.Windows.Forms;

public partial class DataGridViewButtonColumn
{
    /// <summary>
    ///  Gets or sets the command that a click on a button of the column runs, after
    ///  <see cref="DataGridView.CellContentClick"/>. Its parameter is the object of the row (the
    ///  <see cref="DataGridViewRow"/> in a grid without a data source), unless
    ///  <see cref="CommandParameterMember"/> is set. The button is disabled in the rows for which
    ///  <see cref="ICommand.CanExecute(object?)"/> returns <see langword="false"/>.
    /// </summary>
    [Bindable(true)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.CommandComponentCommandDescr))]
    public ICommand? Command
    {
        get => NTCommands?.Settings.Command;
        set
        {
            if (!ReferenceEquals(Command, value))
            {
                NTCommandSettings.Command = value;
                NTCommands!.OnSettingsChanged();
            }
        }
    }

    /// <summary>
    ///  Gets or sets the property of the row's object that returns the command of the row. It is used instead of
    ///  <see cref="Command"/>.
    /// </summary>
    [DefaultValue("")]
    [Category("Data")]
    [Description("The property of the row's object that returns the command of the row.")]
    [AllowNull]
    public string CommandMember
    {
        get => NTCommands?.Settings.CommandMember ?? "";
        set
        {
            if (CommandMember != (value ?? ""))
            {
                NTCommandSettings.CommandMember = value ?? "";
                NTCommands!.OnSettingsChanged();
            }
        }
    }

    /// <summary>
    ///  Gets or sets the property of the row's object that is the parameter of the command. Without one, the
    ///  parameter is the row's object.
    /// </summary>
    [DefaultValue("")]
    [Category("Data")]
    [Description("The property of the row's object that is the parameter of the command; empty: the row's object.")]
    [AllowNull]
    public string CommandParameterMember
    {
        get => NTCommands?.Settings.CommandParameterMember ?? "";
        set
        {
            if (CommandParameterMember != (value ?? ""))
            {
                NTCommandSettings.CommandParameterMember = value ?? "";
                NTCommands!.OnSettingsChanged();
            }
        }
    }

    /// <summary>
    ///  Gets or sets the property of the row's object that disables the button of the row when it is
    ///  <see langword="false"/>.
    /// </summary>
    [DefaultValue("")]
    [Category("Data")]
    [Description("The property of the row's object that disables the button when it is false.")]
    [AllowNull]
    public string EnabledMember
    {
        get => NTCommands?.Settings.EnabledMember ?? "";
        set
        {
            if (EnabledMember != (value ?? ""))
            {
                NTCommandSettings.EnabledMember = value ?? "";
                NTCommands!.OnSettingsChanged();
            }
        }
    }
}
