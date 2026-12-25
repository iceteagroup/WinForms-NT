// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class BindingContext
{
    /// <summary>
    ///  Stops following the lists that nothing here needs any more: a list that lives longer keeps the managers that
    ///  follow it. Managers with handlers of the application stay.
    /// </summary>
    internal void ReleaseUnusedManagers()
    {
        // A related manager uses the manager of its parent.
        bool isReleased;
        do
        {
            isReleased = false;
            foreach ((HashKey key, WeakReference reference) in _listManagers.ToArray())
            {
                if (reference.Target is not BindingManagerBase manager)
                {
                    _listManagers.Remove(key);
                    continue;
                }

                if (manager.IsUsed)
                {
                    continue;
                }

                switch (manager)
                {
                    case RelatedCurrencyManager relatedCurrencyManager:
                        relatedCurrencyManager.Unbind();
                        break;
                    case CurrencyManager currencyManager:
                        currencyManager.Release();
                        break;
                    case RelatedPropertyManager relatedPropertyManager:
                        relatedPropertyManager.Unbind();
                        break;
                }

                _listManagers.Remove(key);
                isReleased = true;
            }
        }
        while (isReleased);
    }
}
