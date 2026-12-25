// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

public partial class ErrorProvider
{
    private DataErrorListener? _errorListener;

    /// <summary>
    ///  Follows the errors of the current item: an <see cref="INotifyDataErrorInfo"/> raises an event when they change,
    ///  which can be long after the change of a value (an asynchronous validation).
    /// </summary>
    private void ListenToErrors(object? current)
    {
        if (current is INotifyDataErrorInfo item)
        {
            _errorListener ??= new DataErrorListener(UpdateBinding);
            if (!_errorListener.Contains(item))
            {
                _errorListener.Release();
                _errorListener.Listen(item);
            }
        }
        else
        {
            _errorListener?.Release();
        }
    }
}
