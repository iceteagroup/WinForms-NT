// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Reflection;

namespace System.Windows.Forms;

// The bindings of the items. The controls of the item template describe the bindings (DataBindings); every item gets
// one DataRepeaterBindingBase per binding, which moves the value between a control of the item and the row (or the
// ItemValueNeeded/ItemValuePushed events in the virtual mode) of the item's index.
public partial class DataRepeater
{
    internal abstract class DataRepeaterBindingBase : IDisposable
    {
        private bool _writing;

        protected DataRepeaterBindingBase(DataRepeater repeater, Control target, Binding binding, DataRepeaterItem repeaterItem)
            : this(repeater, target, (binding ?? throw new ArgumentNullException(nameof(binding))).PropertyName, repeaterItem)
        {
            Binding = binding;
            BindingField = binding.BindingMemberInfo.BindingField;
        }

        protected DataRepeaterBindingBase(DataRepeater repeater, Control target, string propertyName, DataRepeaterItem repeaterItem)
        {
            ArgumentNullException.ThrowIfNull(repeater);
            ArgumentNullException.ThrowIfNull(repeaterItem);
            ArgumentNullException.ThrowIfNull(target);
            ArgumentException.ThrowIfNullOrEmpty(propertyName);

            Target = target;
            DataRepeater = repeater;
            DataRepeaterItem = repeaterItem;
            PropertyName = propertyName;
            PropertyDescriptor = TypeDescriptor.GetProperties(target).Find(propertyName, ignoreCase: true)
                ?? throw new ArgumentException(string.Format(SR.ListBindingBindProperty, propertyName), nameof(propertyName));

            Target.Validating += Control_Validating;
            PropertyDescriptor.AddValueChanged(Target, Control_ValueChanged);
        }

        public DataRepeater DataRepeater { get; }

        public DataRepeaterItem DataRepeaterItem { get; }

        /// <summary>The binding of the template's control this binding applies, or null (virtual mode, default binding property).</summary>
        public Binding Binding { get; }

        public string PropertyName { get; }

        public Control Target { get; }

        public string BindingField { get; }

        public PropertyDescriptor PropertyDescriptor { get; }

        /// <summary>Whether the user changed the value since it was read or written.</summary>
        public bool Modified { get; set; }

        protected bool FormattingEnabled => Binding?.FormattingEnabled ?? false;

        private void Control_Validating(object sender, CancelEventArgs e)
        {
            try
            {
                WriteValue();
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                e.Cancel = true;
                DataRepeater.RaiseDataError(new DataRepeaterDataErrorEventArgs(DataRepeaterItem, Target, PropertyName, ex));
            }
        }

        private void Control_ValueChanged(object sender, EventArgs e)
        {
            if (DataRepeater.Displaying || _writing || DataRepeaterItem.ItemIndex < 0)
            {
                return;
            }

            Modified = true;
            DataRepeaterItem.Modified = true;

            if (Binding is null || Binding.DataSourceUpdateMode == DataSourceUpdateMode.OnPropertyChanged)
            {
                try
                {
                    WriteValue();
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    DataRepeater.RaiseDataError(new DataRepeaterDataErrorEventArgs(DataRepeaterItem, Target, PropertyName, ex));
                }
            }
        }

        protected abstract object GetData();

        protected abstract void SetData(object data);

        private void PushDataIntoControl(object data)
        {
            PropertyDescriptor property = PropertyDescriptor;
            if (data is null or DBNull)
            {
                if (ResetMethod(property) is { } reset)
                {
                    reset.Invoke(Target, null);
                }
                else if (property.Attributes[typeof(DefaultValueAttribute)] is DefaultValueAttribute defaultValue)
                {
                    property.SetValue(Target, defaultValue.Value);
                }
                else if (!property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null)
                {
                    property.SetValue(Target, null);
                }
            }
            else
            {
                property.SetValue(Target, data);
            }

            Modified = false;
        }

        private MethodInfo ResetMethod(PropertyDescriptor property)
            => Target.GetType().GetMethod("Reset" + property.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes);

        /// <summary>Shows the value of the item's row in the control.</summary>
        public void ReadValue()
        {
            // The record reports the value this binding is writing: the control keeps what the user is typing.
            if (_writing || (Binding is not null && Binding.ControlUpdateMode != ControlUpdateMode.OnPropertyChanged))
            {
                return;
            }

            try
            {
                PushDataIntoControl(GetData());
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                DataRepeater.RaiseDataError(new DataRepeaterDataErrorEventArgs(DataRepeaterItem, Target, PropertyName, ex));

                try
                {
                    PushDataIntoControl(null);
                }
                catch (Exception inner) when (!inner.IsCriticalException())
                {
                }
            }
        }

        /// <summary>Writes the value of the control to the item's row.</summary>
        public void WriteValue()
        {
            if (DataRepeaterItem.ItemIndex < 0 || (PropertyDescriptor.SupportsChangeEvents && !Modified))
            {
                return;
            }

            if (Binding is not null && Binding.DataSourceUpdateMode == DataSourceUpdateMode.Never)
            {
                return;
            }

            _writing = true;
            try
            {
                SetData(PropertyDescriptor.GetValue(Target));
            }
            finally
            {
                _writing = false;
            }

            Modified = false;
        }

        /// <summary>The value as the control's property takes it: the Format event of the binding, then its format settings.</summary>
        protected object FormatObject(object value, Type targetType, TypeConverter sourceConverter, TypeConverter targetConverter)
        {
            if (sourceConverter is null && value is not null)
            {
                sourceConverter = TypeDescriptor.GetConverter(value.GetType());
            }

            targetConverter ??= TypeDescriptor.GetConverter(targetType);

            if (Binding is null)
            {
                return Formatter.FormatObject(value, targetType, sourceConverter, targetConverter, string.Empty, null, null, null);
            }

            ConvertEventArgs e = new(value, targetType);
            Binding.NTRaiseFormat(e);

            if (FormattingEnabled)
            {
                if (e.Value != value)
                {
                    return e.Value;
                }

                return Formatter.FormatObject(value, targetType, sourceConverter, targetConverter, Binding.FormatString ?? string.Empty, Binding.FormatInfo, Binding.NullValue, Binding.DataSourceNullValue);
            }

            if (e.Value is not null && targetType.IsInstanceOfType(e.Value))
            {
                return e.Value;
            }

            return Formatter.FormatObject(value, targetType, sourceConverter, targetConverter, string.Empty, null, null, Binding.DataSourceNullValue);
        }

        /// <summary>The control's value as the data takes it: the Parse event of the binding, then its format settings.</summary>
        protected object ParseObject(object value, Type targetType, TypeConverter targetConverter, TypeConverter sourceConverter)
        {
            Type sourceType = value?.GetType() ?? PropertyDescriptor.PropertyType;
            targetConverter ??= TypeDescriptor.GetConverter(targetType);
            sourceConverter ??= TypeDescriptor.GetConverter(sourceType);

            if (Binding is null)
            {
                return Formatter.ParseObject(value, targetType, sourceType, targetConverter, sourceConverter, null, null, null);
            }

            ConvertEventArgs e = new(value, targetType);
            Binding.NTRaiseParse(e);

            if (FormattingEnabled)
            {
                if (!Equals(e.Value, value))
                {
                    return e.Value;
                }

                return Formatter.ParseObject(value, targetType, sourceType, targetConverter, sourceConverter, Binding.FormatInfo, Binding.NullValue, Binding.DataSourceNullValue);
            }

            if (e.Value is not null && (e.Value is DBNull || targetType.IsInstanceOfType(e.Value)))
            {
                return e.Value;
            }

            return Formatter.ParseObject(value, targetType, sourceType, targetConverter, sourceConverter, null, null, Binding.DataSourceNullValue);
        }

        public void Dispose()
        {
            Target.Validating -= Control_Validating;
            PropertyDescriptor.RemoveValueChanged(Target, Control_ValueChanged);
        }
    }

    /// <summary>A binding of a control of an item to a field of the item's row in the data source.</summary>
    internal sealed class DataRepeaterBinding : DataRepeaterBindingBase
    {
        private readonly DataDataManager _dataManager;

        public DataRepeaterBinding(DataRepeater repeater, Control target, Binding binding, DataRepeaterItem repeaterItem)
            : base(repeater, target, binding, repeaterItem)
        {
            _dataManager = (DataDataManager)repeater.DataManager;
        }

        // The record of the item: the row it was given when it was bound. The index of a record changes when rows are
        // inserted, removed or sorted; what the user typed in an item belongs to the record the item shows.
        private object Row => DataRepeaterItem.Record ?? _dataManager.GetRowOrNull(DataRepeaterItem.ItemIndex);

        protected override object GetData()
        {
            object row = Row;
            if (row is null)
            {
                return null;
            }

            PropertyDescriptor property = PropertyDescriptor;
            if (string.IsNullOrWhiteSpace(BindingField))
            {
                // A binding to the row itself (a list of strings or numbers).
                return FormatObject(row, property.PropertyType, null, property.Converter);
            }

            PropertyDescriptor field = _dataManager.GetField(BindingField);
            return field is null ? null : FormatObject(field.GetValue(row), property.PropertyType, field.Converter, property.Converter);
        }

        protected override void SetData(object data)
        {
            object row = Row;
            if (row is null || string.IsNullOrWhiteSpace(BindingField))
            {
                return;
            }

            PropertyDescriptor field = _dataManager.GetField(BindingField);
            if (field is null || field.IsReadOnly)
            {
                return;
            }

            object value = ParseObject(data, field.PropertyType, field.Converter, PropertyDescriptor.Converter);
            if (!Equals(field.GetValue(row), value))
            {
                field.SetValue(row, value);
            }
        }
    }

    /// <summary>
    ///  A binding of a control of an item in the virtual mode: the value comes from <see cref="ItemValueNeeded"/> and
    ///  goes to <see cref="ItemValuePushed"/>.
    /// </summary>
    internal sealed class VirtualDataRepeaterBinding : DataRepeaterBindingBase
    {
        private readonly object _defaultValue;

        public VirtualDataRepeaterBinding(DataRepeater repeater, Control target, string propertyName, DataRepeaterItem repeaterItem)
            : base(repeater, target, propertyName, repeaterItem)
        {
            _defaultValue = PropertyDescriptor.GetValue(Target);
        }

        public VirtualDataRepeaterBinding(DataRepeater repeater, Control target, Binding binding, DataRepeaterItem repeaterItem)
            : base(repeater, target, binding, repeaterItem)
        {
            _defaultValue = PropertyDescriptor.GetValue(Target);
        }

        protected override object GetData()
        {
            if (DataRepeaterItem.ItemIndex < 0)
            {
                return null;
            }

            DataRepeaterItemValueEventArgs args = new(DataRepeaterItem.ItemIndex, Target, PropertyName, _defaultValue);
            DataRepeater.RaiseItemValueNeeded(args);
            return FormatObject(args.Value, PropertyDescriptor.PropertyType, null, PropertyDescriptor.Converter);
        }

        protected override void SetData(object data)
        {
            if (DataRepeaterItem.ItemIndex < 0)
            {
                return;
            }

            data = ParseObject(data, PropertyDescriptor.PropertyType, PropertyDescriptor.Converter, null);
            DataRepeater.RaiseItemValuePushed(new DataRepeaterItemValueEventArgs(DataRepeaterItem.ItemIndex, Target, PropertyName, data));
        }
    }
}
