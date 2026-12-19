// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;

namespace OxyPlotBrowser;

/// <summary>
///  A settings provider that keeps the values in memory for the page's lifetime. In the browser the default
///  <see cref="LocalFileSettingsProvider"/> cannot save: <c>Environment.GetFolderPath</c> returns an empty string for
///  every special folder on .NET for WebAssembly, so its user.config has no path and <c>Save()</c> throws
///  <see cref="ConfigurationErrorsException"/>. <see cref="Use"/> gives every property of a settings class this provider.
/// </summary>
internal sealed class SessionSettingsProvider : SettingsProvider
{
	private readonly Dictionary<string, object> _values = [];

	public override string ApplicationName { get; set; } = "OxyPlotBrowser";

	public static void Use(ApplicationSettingsBase settings)
	{
		SessionSettingsProvider provider = new();
		provider.Initialize(nameof(SessionSettingsProvider), new NameValueCollection());
		settings.Providers.Add(provider);
		foreach (SettingsProperty property in settings.Properties)
			property.Provider = provider;
	}

	public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context, SettingsPropertyCollection collection)
	{
		SettingsPropertyValueCollection values = [];
		foreach (SettingsProperty property in collection)
		{
			SettingsPropertyValue value = new(property);
			if (_values.TryGetValue(property.Name, out object stored))
			{
				value.PropertyValue = stored;
				value.IsDirty = false;
			}

			values.Add(value);
		}

		return values;
	}

	public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection collection)
	{
		foreach (SettingsPropertyValue value in collection)
			_values[value.Name] = value.PropertyValue;
	}
}
