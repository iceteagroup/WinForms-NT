// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Dialogs;
using RelayCrm.Services;

namespace RelayCrm
{
	internal static class Program
	{
		/// <summary>
		///  Runs Relay CRM. The development switches of the WinForms and Wisej apps: <c>--user=1</c> signs in without the
		///  dialog, <c>--page=DealsView</c> opens a page, <c>--contact=5</c>, <c>--company=5</c>, <c>--deal=5</c> open a
		///  record (also as <c>--user 1</c>). Options of the sample: <c>--theme dark</c> (or light), <c>--size WxH</c>
		///  (the client size, 1440x900 by default), <c>--search &lt;query&gt;</c> opens the search palette, and
		///  <c>--snapshot &lt;dir&gt;</c> renders every page and the main dialogs in the
		///  light and the dark theme with the headless platform and saves them as &lt;dir&gt;/&lt;theme&gt;-NN-&lt;name&gt;.png,
		///  then exits (see <see cref="Shots"/>).
		/// </summary>
		[STAThread]
		private static int Main(string[] args)
		{
			// amounts are in USD and dates in US English everywhere, as in the Wisej app (Fmt.Culture).
			CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Fmt.Culture;
			Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = Fmt.Culture;

			// MCP (docs/MCP.md, "Hooks"): when an agent drives the CRM, every call is audited in the trace output, and the
			// agent may not reset the demo data. Enabled with WINFORMS_NT_MCP=1.
			if (Environment.GetEnvironmentVariable("WINFORMS_NT_MCP") is { Length: > 0 } mcp && mcp != "0")
			{
				Application.EnableMcp(new McpOptions
				{
					Name = mcp == "1" ? null : mcp,
					BeforeCall = call =>
					{
						if (call.Tool is "invoke" or "click" && call.Arguments["target"]?.ToString() == "buttonResetDemo")
							call.Refuse("the agent may not reset the demo data");
					},
					AfterCall = call => System.Diagnostics.Trace.WriteLine($"MCP #{call.CallId} {call.Client}: {call.Tool} {call.Outcome} in " +
						$"{call.Duration.TotalMilliseconds:0} ms" + (call.Error is null ? "" : " (" + call.Error + ")")),
				});
			}

			// --snapshot, not --shot: WinForms-NT reads --shot (and --script, --do) itself (docs/RUNNER.md).
			string shot = Option(args, "--snapshot");
			if (shot is not null)
			{
				Application.SetPlatform(new System.Windows.Forms.Platform.Headless.HeadlessPlatform(new Size(1920, 1200)));
				System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = true;
			}

			Application.ThreadException += (s, e) => Notify.Error("Unexpected error: " + e.Exception.GetBaseException().Message);
			Rc.UseTheme(Option(args, "--theme"));

			if (!Notify.Try(DbSeeder.EnsureReady, "Opening the database"))
				return 1;

			StartOptions options = StartOptions.Parse(args);
			if (shot is not null)
				options.UserId ??= 1;
			if (options.UserId != null)
				Notify.Try(() => CurrentUser.SignIn(options.UserId.Value), "Signing in");

			if (!CurrentUser.IsSignedIn && !SignInDialog.SignIn())
				return 0;

			MainForm form = new(options) { StartPosition = FormStartPosition.CenterScreen };
			Size size = new(1440, 900);
			if (Option(args, "--size") is string text && text.Split('x', 'X') is [string w, string h] &&
				int.TryParse(w, out int width) && int.TryParse(h, out int height))
				size = new Size(width, height);
			form.ClientSize = size;

			if (shot is not null)
				return Shots.Run(form, shot);

			if (Option(args, "--search") is string query)
				form.Shown += (s, e) => form.BeginInvoke(() => form.ShowSearch(query));

			Application.Run(form);
			return 0;
		}

		/// <summary>The value after an option (<c>--theme dark</c>) or in it (<c>--theme=dark</c>).</summary>
		internal static string Option(string[] args, string name)
		{
			int index = Array.IndexOf(args, name);
			if (index >= 0 && index + 1 < args.Length)
				return args[index + 1];

			return args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?.Substring(name.Length + 1);
		}
	}

	/// <summary>The development switches of the WinForms and Wisej apps (--user=1, --page=DealsView, --contact=5...).</summary>
	public class StartOptions
	{
		public int? UserId { get; set; }
		public string Page { get; set; }
		public int? ContactId { get; set; }
		public int? CompanyId { get; set; }
		public int? DealId { get; set; }

		public static StartOptions Parse(string[] args)
		{
			StartOptions options = new();
			args ??= Array.Empty<string>();
			for (int i = 0; i < args.Length; i++)
			{
				string[] parts = args[i].TrimStart('-', '/').Split(new[] { '=' }, 2);
				string name = parts[0].ToLowerInvariant();
				string value = parts.Length == 2 ? parts[1] : i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal) ? args[i + 1] : null;
				if (value is null)
					continue;

				int.TryParse(value, out int id);
				switch (name)
				{
					case "user": options.UserId = id > 0 ? id : null; break;
					case "page": options.Page = value; break;
					case "contact": options.ContactId = id > 0 ? id : null; break;
					case "company": options.CompanyId = id > 0 ? id : null; break;
					case "deal": options.DealId = id > 0 ? id : null; break;
				}
			}

			return options;
		}
	}
}
