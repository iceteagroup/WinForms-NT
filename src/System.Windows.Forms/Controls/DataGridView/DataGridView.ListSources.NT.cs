// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    // The lists of the combo box cells whose source is a sequence but not a list: the cells share them.
    private Dictionary<object, IList>? _listSources;

    /// <summary>Gets what a combo box cell binds to for <paramref name="dataSource"/>.</summary>
    internal object GetListSource(object dataSource)
    {
        if (!SourceList.IsSupported(dataSource))
        {
            return dataSource;
        }

        _listSources ??= new(ReferenceEqualityComparer.Instance);
        if (!_listSources.TryGetValue(dataSource, out IList? list))
        {
            list = SourceList.Create((IEnumerable)dataSource, forControl: true)!;
            _listSources.Add(dataSource, list);
        }

        return list;
    }

    /// <summary>A sequence that is set again is read again.</summary>
    internal void ResetListSource(object? dataSource)
    {
        if (dataSource is not null)
        {
            _listSources?.Remove(dataSource);
        }
    }

    /// <summary>
    ///  A data source that is a component may live longer than the grid: it must not keep the grid and its cells.
    /// </summary>
    private void UnwireDataSources()
    {
        if (DataSource is Component component)
        {
            component.Disposed -= OnDataSourceDisposed;
        }

        foreach (DataGridViewColumn column in Columns)
        {
            if (column.CellTemplate is not DataGridViewComboBoxCell template)
            {
                continue;
            }

            template.UnwireDataSource();
            for (int i = 0; i < Rows.Count; i++)
            {
                (Rows.SharedRow(i).Cells[column.Index] as DataGridViewComboBoxCell)?.UnwireDataSource();
            }
        }
    }

    private void ReleaseListSources()
    {
        if (_listSources is not null)
        {
            foreach (IList list in _listSources.Values)
            {
                (list as ISourceList)?.Release();
            }

            _listSources = null;
        }
    }
}
