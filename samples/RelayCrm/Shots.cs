// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Dialogs;
using RelayCrm.Services;
using RelayCrm.Views;

namespace RelayCrm
{
	/// <summary>
	///  <c>--snapshot &lt;dir&gt;</c>: renders every page, the detail pages, the second modes of Deals and Activities and the
	///  dialogs, in the light and the dark theme, and saves them as &lt;dir&gt;/&lt;theme&gt;-NN-&lt;name&gt;.png.
	///  RELAY_SHOT_ONLY=name1,name2 renders only those (the names of the files without the number).
	/// </summary>
	internal static class Shots
	{
		public static int Run(MainForm form, string directory)
		{
			Directory.CreateDirectory(directory);
			string[] only = Environment.GetEnvironmentVariable("RELAY_SHOT_ONLY")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			string[] themes = Environment.GetEnvironmentVariable("RELAY_SHOT_THEMES")?.Split(',') ?? new[] { "light", "dark" };
			form.Show();
			Settle();

			foreach (string theme in themes)
			{
				Rc.UseTheme(theme);
				Settle();
				int index = 1;

				void Page(string name, Action show)
				{
					string file = Path.Combine(directory, $"{theme}-{index++:00}-{name}.png");
					if (only is not null && !only.Contains(name, StringComparer.OrdinalIgnoreCase))
						return;

					show();
					Settle();
					SaveClient(form, file);
				}

				void Dialog(string name, Func<Form> create)
				{
					string file = Path.Combine(directory, $"{theme}-{index++:00}-{name}.png");
					if (only is not null && !only.Contains(name, StringComparer.OrdinalIgnoreCase))
						return;

					using Form dialog = create();
					dialog.StartPosition = FormStartPosition.Manual;
					dialog.Location = new Point(form.Left + 80, form.Top + 80);
					dialog.Show(form);
					Settle();
					using (Bitmap bitmap = new(dialog.Width, dialog.Height, PixelFormat.Format32bppArgb))
					{
						dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, dialog.Width, dialog.Height));
						bitmap.Save(file, ImageFormat.Png);
					}

					Console.WriteLine(file);
					dialog.Close();
					Settle();
				}

				foreach ((string view, string text, _) in MainForm.Pages)
					Page(view, () => form.SelectPage(view));

				Page("DealsView-list", () => (form.SelectPage("DealsView") as DealsView)?.ShowList(new DealFilter { OpenOnly = true, Caption = "Open pipeline" }));
				Page("ActivitiesView-list", () => ClickTool(form.SelectPage("ActivitiesView"), "toolStrip", "buttonList"));
				Page("ContactDetailView", () => Navigator.OpenContact(FirstId<Contact>()));
				Page("CompanyDetailView", () => Navigator.OpenCompany(FirstId<Company>()));
				Page("SettingsView-users", () => SelectTab(form.SelectPage("SettingsView"), 1));
				Page("SettingsView-stages", () => SelectTab(form.SelectPage("SettingsView"), 2));
				form.SelectPage("DashboardView");

				Dialog("DealDetailDialog", () =>
				{
					DealDetailDialog dialog = new();
					dialog.LoadDeal(FirstId<Deal>());
					return dialog;
				});
				Dialog("ContactEditDialog", () => ContactEditDialog.Preview(FirstId<Contact>()));
				Dialog("CompanyEditDialog", () => CompanyEditDialog.Preview(FirstId<Company>()));
				Dialog("DealEditDialog", () => DealEditDialog.Preview(FirstId<Deal>()));
				Dialog("TaskEditDialog", () => TaskEditDialog.Preview(FirstId<CrmTask>()));
				Dialog("LogActivityDialog", () => LogActivityDialog.Preview(FirstId<Contact>(), subject: "Call with the buyer"));
				Dialog("FilterDialog", () =>
				{
					List<Services.FilterField> fields = new()
					{
						new("FullName", "Name", Services.FilterFieldType.Text),
						new("Stage", "Lifecycle stage", Services.FilterFieldType.Choice, Enum.GetNames(typeof(LifecycleStage))),
						new("LastContacted", "Last contacted", Services.FilterFieldType.Date),
					};
					FilterQuery query = new() { MatchAll = true };
					query.Rules.Add(new FilterRule { Field = fields[1], Operator = FilterOperator.Equal, Value = "Customer" });
					return FilterDialog.Preview(fields, query);
				});
				Dialog("LostReasonDialog", () => LostReasonDialog.Preview("Annual licence renewal"));
				Dialog("ConfirmDialog", () => ConfirmDialog.Preview("Delete contact", "Delete Ada Park? Their activities, tasks and deals are kept without the contact.", "Delete"));
				Dialog("InviteUserDialog", () => InviteUserDialog.Preview());
				Dialog("SignInDialog", () => SignInDialog.Preview());
			}

			form.Close();
			return 0;
		}

		private static int FirstId<T>() where T : Entity
		{
			using IUnitOfWork uow = Store.Open();
			return typeof(T) switch
			{
				Type t when t == typeof(Contact) => uow.Contacts.Query().OrderBy(c => c.Id).Select(c => c.Id).First(),
				Type t when t == typeof(Company) => uow.Companies.Query().OrderBy(c => c.Id).Select(c => c.Id).First(),
				Type t when t == typeof(Deal) => uow.Deals.Query().OrderBy(d => d.Id).Select(d => d.Id).First(),
				_ => uow.Tasks.Query().OrderBy(t => t.Id).Select(t => t.Id).First(),
			};
		}

		private static void ClickTool(Control view, string strip, string button)
		{
			if (view?.Controls.Find(strip, true).FirstOrDefault() is ToolStrip toolStrip && toolStrip.Items[button] is ToolStripItem item)
				item.PerformClick();
		}

		private static void SelectTab(Control view, int index)
		{
			if (view?.Controls.Find("tabControl", true).FirstOrDefault() is TabControl tabs && index < tabs.TabCount)
				tabs.SelectedIndex = index;
		}

		private static void SaveClient(Form form, string file)
		{
			using Bitmap whole = new(form.Width, form.Height, PixelFormat.Format32bppArgb);
			form.DrawToBitmap(whole, new Rectangle(0, 0, form.Width, form.Height));
			Rectangle client = form.RectangleToScreen(form.ClientRectangle);
			using Bitmap bitmap = new(form.ClientSize.Width, form.ClientSize.Height, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
				g.DrawImage(whole, -(client.X - form.Bounds.X), -(client.Y - form.Bounds.Y));
			bitmap.Save(file, ImageFormat.Png);
			Console.WriteLine(file);
		}

		private static void Settle()
		{
			for (int i = 0; i < 6; i++)
			{
				Application.DoEvents();
				Thread.Sleep(30);
			}
		}
	}
}
