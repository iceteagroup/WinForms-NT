// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Identifies an element in the dataGridView (base class for TCell, TBand, TRow, TColumn.
/// </summary>
public class DataGridViewElement
{
    private DataGridView? _dataGridView;

    /// <summary>
    ///  Initializes a new instance of the <see cref="DataGridViewElement"/> class.
    /// </summary>
    public DataGridViewElement()
    {
        if (FinalizerIsEmpty(GetType()))
        {
            GC.SuppressFinalize(this);
        }

        State = DataGridViewElementStates.Visible;
    }

    /// <summary>
    ///  The subclasses of DataGridViewElement whose finalizer is empty (their Dispose(false) releases nothing), so
    ///  that the constructor does not leave them to the finalizer thread. See https://github.com/dotnet/winforms/issues/6858.
    ///  WinForms-NT adds the DataGridView column and cell types of the modern controls (Modern/DataGridViewColumns),
    ///  which are in this assembly too. A type that releases unmanaged resources in Dispose(false) must not be listed;
    ///  DataGridViewElementFinalizerTests checks that every band and cell type of the assembly is listed.
    /// </summary>
    private static readonly HashSet<Type> s_emptyFinalizers =
    [
        typeof(DataGridViewBand), typeof(DataGridViewColumn),
        typeof(DataGridViewButtonColumn), typeof(DataGridViewCheckBoxColumn),
        typeof(DataGridViewComboBoxColumn), typeof(DataGridViewImageColumn),
        typeof(DataGridViewLinkColumn), typeof(DataGridViewTextBoxColumn),
        typeof(DataGridViewRow), typeof(DataGridViewCell),
        typeof(DataGridViewButtonCell), typeof(DataGridViewCheckBoxCell),
        typeof(DataGridViewComboBoxCell), typeof(DataGridViewHeaderCell),
        typeof(DataGridViewColumnHeaderCell), typeof(DataGridViewTopLeftHeaderCell),
        typeof(DataGridViewRowHeaderCell), typeof(DataGridViewImageCell),
        typeof(DataGridViewLinkCell), typeof(DataGridViewTextBoxCell),

        // The modern columns (they only unsubscribe events when disposing).
        typeof(DataGridViewActionsColumn), typeof(DataGridViewActionsCell),
        typeof(DataGridViewAvatarColumn), typeof(DataGridViewAvatarCell),
        typeof(DataGridViewChipColumn), typeof(DataGridViewChipCell),
        typeof(DataGridViewMeterColumn), typeof(DataGridViewMeterCell),
        typeof(DataGridViewSparklineColumn), typeof(DataGridViewSparklineCell),
        typeof(DataGridViewSubtitleColumn), typeof(DataGridViewSubtitleCell),
        typeof(DataGridViewVisualCell),
    ];

    /// <summary>Whether instances of <paramref name="type"/> skip the finalizer (see <see cref="s_emptyFinalizers"/>).</summary>
    internal static bool FinalizerIsEmpty(Type type) => s_emptyFinalizers.Contains(type);

    internal DataGridViewElement(DataGridViewElement dgveTemplate)
    {
        // Selected and Displayed states are not inherited
        State = dgveTemplate.State & (DataGridViewElementStates.Frozen | DataGridViewElementStates.ReadOnly | DataGridViewElementStates.Resizable | DataGridViewElementStates.ResizableSet | DataGridViewElementStates.Visible);
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public virtual DataGridViewElementStates State { get; internal set; }

    internal bool StateIncludes(DataGridViewElementStates elementState)
    {
        return (State & elementState) == elementState;
    }

    internal bool StateExcludes(DataGridViewElementStates elementState)
    {
        return (State & elementState) == 0;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataGridView? DataGridView
    {
        get => _dataGridView;
        internal set
        {
            if (_dataGridView != value)
            {
                _dataGridView = value;
                OnDataGridViewChanged();
            }
        }
    }

    protected virtual void OnDataGridViewChanged()
    {
    }

    protected void RaiseCellClick(DataGridViewCellEventArgs e)
    {
        _dataGridView?.OnCellClickInternal(e);
    }

    protected void RaiseCellContentClick(DataGridViewCellEventArgs e)
    {
        _dataGridView?.OnCellContentClickInternal(e);
    }

    protected void RaiseCellContentDoubleClick(DataGridViewCellEventArgs e)
    {
        _dataGridView?.OnCellContentDoubleClickInternal(e);
    }

    protected void RaiseCellValueChanged(DataGridViewCellEventArgs e)
    {
        _dataGridView?.OnCellValueChangedInternal(e);
    }

    protected void RaiseDataError(DataGridViewDataErrorEventArgs e)
    {
        _dataGridView?.OnDataErrorInternal(e);
    }

    protected void RaiseMouseWheel(MouseEventArgs e)
    {
        _dataGridView?.OnMouseWheelInternal(e);
    }
}
