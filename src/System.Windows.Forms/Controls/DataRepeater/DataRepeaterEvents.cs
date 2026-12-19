// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.ItemsAdded"/>,
///  <see cref="DataRepeater.ItemsRemoved"/>, <see cref="DataRepeater.UserAddedItems"/> and
///  <see cref="DataRepeater.UserDeletedItems"/> events.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterAddRemoveItemsEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterAddRemoveItemsEventHandler(object sender, DataRepeaterAddRemoveItemsEventArgs e);

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.UserDeletingItems"/> event.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterAddRemoveItemsCancelEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterAddRemoveItemsCancelEventHandler(object sender, DataRepeaterAddRemoveItemsCancelEventArgs e);

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.DataError"/> event.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterDataErrorEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterDataErrorEventHandler(object sender, DataRepeaterDataErrorEventArgs e);

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.ItemCloning"/> event.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterItemCloneEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterItemCloneEventHandler(object sender, DataRepeaterItemCloneEventArgs e);

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.ItemCloned"/>,
///  <see cref="DataRepeater.ItemSelected"/> and <see cref="DataRepeater.ItemUpdate"/> events.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterItemEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterItemEventHandler(object sender, DataRepeaterItemEventArgs e);

/// <summary>
///  Represents the method that will handle the <see cref="DataRepeater.ItemValueNeeded"/> and
///  <see cref="DataRepeater.ItemValuePushed"/> events.
/// </summary>
/// <param name="sender">The source of the event.</param>
/// <param name="e">A <see cref="DataRepeaterItemValueEventArgs"/> that contains the event data.</param>
public delegate void DataRepeaterItemValueEventHandler(object sender, DataRepeaterItemValueEventArgs e);

/// <summary>
///  Provides data for the <see cref="DataRepeater.ItemsAdded"/>, <see cref="DataRepeater.ItemsRemoved"/>,
///  <see cref="DataRepeater.UserAddedItems"/> and <see cref="DataRepeater.UserDeletedItems"/> events.
/// </summary>
public class DataRepeaterAddRemoveItemsEventArgs : EventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterAddRemoveItemsEventArgs"/> class.
    /// </summary>
    /// <param name="index">The index of the <see cref="DataRepeaterItem"/> that is being added or deleted.</param>
    /// <param name="count">The number of items being added or deleted.</param>
    public DataRepeaterAddRemoveItemsEventArgs(int index, int count)
    {
        ItemIndex = index;
        ItemCount = count;
    }

    /// <summary>Returns the number of items being added to or deleted from a <see cref="DataRepeater"/> control.</summary>
    public int ItemCount { get; }

    /// <summary>Returns the index of the item being added to or deleted from a <see cref="DataRepeater"/> control.</summary>
    public int ItemIndex { get; }
}

/// <summary>
///  Provides data for the <see cref="DataRepeater.UserDeletingItems"/> event.
/// </summary>
public class DataRepeaterAddRemoveItemsCancelEventArgs : CancelEventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterAddRemoveItemsCancelEventArgs"/> class.
    /// </summary>
    /// <param name="index">The index of the <see cref="DataRepeaterItem"/> that is being deleted.</param>
    /// <param name="count">The number of items being deleted.</param>
    public DataRepeaterAddRemoveItemsCancelEventArgs(int index, int count)
    {
        ItemIndex = index;
        ItemCount = count;
    }

    /// <summary>Returns the number of items being deleted.</summary>
    public int ItemCount { get; }

    /// <summary>Returns the index of the item that is being deleted.</summary>
    public int ItemIndex { get; }
}

/// <summary>
///  Provides data for the <see cref="DataRepeater.DataError"/> event.
/// </summary>
public class DataRepeaterDataErrorEventArgs : EventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterDataErrorEventArgs"/> class.
    /// </summary>
    /// <param name="item">The <see cref="DataRepeaterItem"/> that raised the data error.</param>
    /// <param name="control">The child control that raised the data error.</param>
    /// <param name="property">The property of the control that raised the data error.</param>
    /// <param name="ex">The exception object.</param>
    public DataRepeaterDataErrorEventArgs(DataRepeaterItem item, Control control, string property, Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        Exception = ex;
        Control = control;
        ThrowException = false;
        PropertyName = property;
        DataRepeaterItem = item;
    }

    /// <summary>Returns the child control of a <see cref="DataRepeaterItem"/> that raised the data error.</summary>
    public Control Control { get; }

    /// <summary>Returns the <see cref="DataRepeaterItem"/> that raised the data error.</summary>
    public DataRepeaterItem DataRepeaterItem { get; }

    /// <summary>Returns the <see cref="System.Exception"/> object that represents the error.</summary>
    public Exception Exception { get; }

    /// <summary>Returns the name of the property of the control that raised the error.</summary>
    public string PropertyName { get; }

    /// <summary>Returns or sets whether to throw an exception after code execution exits the <see cref="DataRepeater.DataError"/> event handler.</summary>
    public bool ThrowException { get; set; }
}

/// <summary>
///  Provides data for the <see cref="DataRepeater.ItemCloning"/> event.
/// </summary>
public class DataRepeaterItemCloneEventArgs : EventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterItemCloneEventArgs"/> class.
    /// </summary>
    /// <param name="source">The <see cref="DataRepeaterItem"/> from which the new <see cref="DataRepeaterItem"/> will be cloned.</param>
    public DataRepeaterItemCloneEventArgs(DataRepeaterItem source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source;
    }

    /// <summary>Returns or sets whether the cloning is handled by the developer: the <see cref="Target"/> is used as it is.</summary>
    public bool Handled { get; set; }

    /// <summary>Returns the <see cref="DataRepeaterItem"/> from which the new <see cref="DataRepeaterItem"/> will be cloned.</summary>
    public DataRepeaterItem Source { get; }

    /// <summary>Returns or sets the new <see cref="DataRepeaterItem"/> that will be the result of the cloning operation.</summary>
    public DataRepeaterItem Target { get; set; }
}

/// <summary>
///  Provides data for the <see cref="DataRepeater.ItemCloned"/>, <see cref="DataRepeater.ItemSelected"/> and
///  <see cref="DataRepeater.ItemUpdate"/> events.
/// </summary>
public class DataRepeaterItemEventArgs : EventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterItemEventArgs"/> class.
    /// </summary>
    /// <param name="item">The <see cref="DataRepeaterItem"/> the event is about.</param>
    public DataRepeaterItemEventArgs(DataRepeaterItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        DataRepeaterItem = item;
    }

    /// <summary>Returns the <see cref="DataRepeaterItem"/> the event is about.</summary>
    public DataRepeaterItem DataRepeaterItem { get; }
}

/// <summary>
///  Provides data for the <see cref="DataRepeater.ItemValueNeeded"/> and <see cref="DataRepeater.ItemValuePushed"/> events.
/// </summary>
public class DataRepeaterItemValueEventArgs : EventArgs
{
    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeaterItemValueEventArgs"/> class.
    /// </summary>
    /// <param name="itemIndex">The index of the <see cref="DataRepeaterItem"/> that contains the control that is raising the event.</param>
    /// <param name="control">The child control that is raising the event.</param>
    /// <param name="propertyName">The property of the control that has changed or that needs data.</param>
    /// <param name="value">The property value that has changed.</param>
    public DataRepeaterItemValueEventArgs(int itemIndex, Control control, string propertyName, object value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemIndex);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentException.ThrowIfNullOrEmpty(propertyName);

        ItemIndex = itemIndex;
        Control = control;
        PropertyName = propertyName;
        Value = value;
    }

    /// <summary>Returns the child control of a <see cref="DataRepeaterItem"/> that is raising the event.</summary>
    public Control Control { get; }

    /// <summary>Returns the index of the <see cref="DataRepeaterItem"/> that contains the control that is raising the event.</summary>
    public int ItemIndex { get; }

    /// <summary>Returns the name of the data-bound property of the control that is raising the event.</summary>
    public string PropertyName { get; }

    /// <summary>Returns or sets the property value: the value to display (<see cref="DataRepeater.ItemValueNeeded"/>) or the value the user entered (<see cref="DataRepeater.ItemValuePushed"/>).</summary>
    public object Value { get; set; }
}
