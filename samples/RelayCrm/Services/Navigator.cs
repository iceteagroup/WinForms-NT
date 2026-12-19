// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Windows.Forms;
using RelayCrm.Dialogs;
using RelayCrm.Views;

namespace RelayCrm.Services
{
	/// <summary>Navigation between pages and records, used by every view, the dashboard drill-downs and Ctrl+K.</summary>
	public static class Navigator
	{
		private static MainForm Shell => MainForm.Instance;

		/// <summary>Shows a page by its view name (DashboardView, ContactsView, ...).</summary>
		public static Control ShowPage(string viewName) => Shell?.SelectPage(viewName);

		public static void OpenContact(int contactId)
		{
			ContactDetailView view = new();
			view.LoadContact(contactId);
			Shell?.ShowDetail(view, "ContactsView");
		}

		public static void OpenCompany(int companyId)
		{
			CompanyDetailView view = new();
			view.LoadCompany(companyId);
			Shell?.ShowDetail(view, "CompaniesView");
		}

		/// <summary>Opens the deal detail dialog; returns true when the deal was changed.</summary>
		public static bool OpenDeal(int dealId)
		{
			using DealDetailDialog dialog = new();
			dialog.LoadDeal(dealId);
			dialog.ShowDialog(Shell);
			return dialog.Changed;
		}

		/// <summary>Opens the deals page as a list filtered by <paramref name="filter"/> (dashboard drill-down).</summary>
		public static void OpenDeals(DealFilter filter) => (ShowPage("DealsView") as DealsView)?.ShowList(filter);

		/// <summary>Opens the contacts page with a quick filter selected.</summary>
		public static void OpenContacts(ContactQuickFilter quickFilter) => (ShowPage("ContactsView") as ContactsView)?.SelectQuickFilter(quickFilter);

		/// <summary>Goes back to the list page a detail page was opened from.</summary>
		public static void Back() => Shell?.GoBack();

		/// <summary>Updates the counters of the navigation bar and the header (overdue tasks).</summary>
		public static void RefreshBadges() => Shell?.RefreshBadges();

		/// <summary>Shows the dashboard again with fresh data (after the demo data was reset).</summary>
		public static void Reload()
		{
			// after the current event: the page that asked for it is disposed by the reload.
			Shell?.BeginInvoke(new Action(Shell.Reload));
		}
	}
}
