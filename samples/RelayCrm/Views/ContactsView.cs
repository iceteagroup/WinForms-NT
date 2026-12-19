// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Dialogs;
using RelayCrm.Services;
using FilterField = RelayCrm.Services.FilterField;
using FilterFieldType = RelayCrm.Services.FilterFieldType;

namespace RelayCrm.Views
{
	/// <summary>
	///  The contacts list: search, quick filters with counts, advanced filter, column chooser, CSV export and row
	///  actions (log call or email, edit, delete).
	/// </summary>
	public partial class ContactsView : UserControl, IRefreshable
	{
		// all contacts as loaded from the store; filtering happens in memory.
		private List<ContactRow> allRows = new();
		private ContactQuickFilter quickFilter;
		private FilterQuery advancedFilter = new();
		private FilterField[] filterFields;

		public ContactsView()
		{
			InitializeComponent();

			ToneExtensions.AddStageTones(this.colStage.ToneMap);
			this.quickFilter = ContactService.DefaultQuickFilter;
			SetupFilterFields();
			RefreshData();
		}

		/// <summary>Selects a quick filter (All, Leads, Prospects, Customers, My contacts) and updates the list.</summary>
		public void SelectQuickFilter(ContactQuickFilter filter)
		{
			this.quickFilter = filter;
			ApplyFilters();
		}

		/// <summary>Reloads the contacts from the store, keeping search and filters.</summary>
		public void RefreshData()
		{
			List<ContactRow> rows = null;
			if (Notify.Try(() => rows = ContactService.Rows(), "Loading the contacts"))
				this.allRows = rows;
			ApplyFilters();
		}

		private void SetupFilterFields()
		{
			string[] owners = Array.Empty<string>();
			Notify.Try(() => owners = LookupService.Users().Select(u => u.Name).ToArray(), "Loading the users");

			this.filterFields = new[]
			{
				new FilterField("FullName", "Name", FilterFieldType.Text),
				new FilterField("Title", "Job title", FilterFieldType.Text),
				new FilterField("Company", "Company", FilterFieldType.Text),
				new FilterField("Email", "Email", FilterFieldType.Text),
				new FilterField("Phone", "Phone", FilterFieldType.Text),
				new FilterField("Stage", "Lifecycle stage", FilterFieldType.Choice, Enum.GetNames(typeof(LifecycleStage))),
				new FilterField("Owner", "Owner", FilterFieldType.Choice, owners),
				new FilterField("LeadSource", "Lead source", FilterFieldType.Choice, LookupService.LeadSources),
				new FilterField("Tags", "Tags", FilterFieldType.Text),
				new FilterField("LastContacted", "Last contacted", FilterFieldType.Date),
				new FilterField("CreatedAt", "Created", FilterFieldType.Date),
			};
		}

		/// <summary>Applies search and advanced filter, updates the quick filter counts, then the quick filter and the grid.</summary>
		private void ApplyFilters()
		{
			string search = this.textSearch.Text;
			IEnumerable<ContactRow> matching = this.allRows.Where(r => ContactService.MatchesSearch(r, search));
			matching = QueryFilter.Apply(matching, this.advancedFilter);
			List<ContactRow> list = matching.ToList();

			var counts = ContactService.QuickFilterCounts(list);
			SegmentCollection segments = this.segmentedQuick.Items;
			for (int i = 0; i < segments.Count; i++)
				segments[i].Count = counts[(ContactQuickFilter)i];
			this.segmentedQuick.SelectedIndex = (int)this.quickFilter;

			List<ContactRow> rows = list.Where(r => ContactService.InQuickFilter(r, this.quickFilter)).ToList();

			// keep the sort order the user chose by clicking a header.
			DataGridViewColumn sortColumn = this.dataGridView.SortedColumn;
			SortOrder sortOrder = this.dataGridView.SortOrder;
			this.dataGridView.DataSource = new SortableBindingList<ContactRow>(rows);
			if (sortColumn != null && sortOrder != SortOrder.None)
				this.dataGridView.Sort(sortColumn, sortOrder == SortOrder.Ascending ? ListSortDirection.Ascending : ListSortDirection.Descending);

			this.labelCount.Text = rows.Count == this.allRows.Count
				? this.allRows.Count + " contacts"
				: rows.Count + " of " + this.allRows.Count + " contacts";

			bool filtered = !QueryFilter.IsEmpty(this.advancedFilter);
			this.labelAdvanced.Text = filtered ? "Filter: " + this.advancedFilter : "";
			this.buttonFilter.Checked = filtered;
			this.buttonClearFilter.Visible = filtered || search.Trim().Length > 0 || this.quickFilter != ContactQuickFilter.All;

			GridHelper.ShowEmpty(this.emptyState, rows.Count == 0,
				this.allRows.Count == 0 ? "No contacts yet." : "No contacts match the search and the filters.",
				this.allRows.Count == 0 ? null : "Clear the filters");
			UpdateButtons();
		}

		private void ClearFilters()
		{
			this.textSearch.TextChanged -= textSearch_TextChanged;
			this.textSearch.Text = "";
			this.textSearch.TextChanged += textSearch_TextChanged;
			this.advancedFilter = new FilterQuery();
			this.quickFilter = ContactQuickFilter.All;
			ApplyFilters();
		}

		private ContactRow SelectedRow => GridHelper.Current<ContactRow>(this.dataGridView);

		private void UpdateButtons()
		{
			bool selected = SelectedRow != null;
			this.buttonEdit.Enabled = this.buttonDelete.Enabled = this.buttonLogCall.Enabled = this.buttonLogEmail.Enabled = selected;
		}

		private void DeleteContact(ContactRow row)
		{
			if (!ConfirmDialog.Ask("Delete contact",
				"Delete " + row.FullName + "? Their activities, tasks and deals are kept without the contact.", "Delete"))
				return;

			if (Notify.Try(() => ContactService.Delete(row.Id), "Deleting the contact"))
			{
				Notify.Success(row.FullName + " deleted.");
				RefreshData();
			}
		}

		#region Handlers

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			this.textSearch.Focus();
		}

		private void buttonNew_Click(object sender, EventArgs e)
		{
			if (ContactEditDialog.Edit(null))
				RefreshData();
		}

		private void textSearch_TextChanged(object sender, EventArgs e) => ApplyFilters();

		private void segmentedQuick_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (this.segmentedQuick.SelectedIndex < 0 || this.segmentedQuick.SelectedIndex == (int)this.quickFilter)
				return;

			this.quickFilter = (ContactQuickFilter)this.segmentedQuick.SelectedIndex;
			ApplyFilters();
		}

		private void buttonFilter_Click(object sender, EventArgs e)
		{
			FilterQuery query = FilterDialog.Edit(this.filterFields, this.advancedFilter);
			if (query == null)
				return;

			this.advancedFilter = query;
			ApplyFilters();
		}

		private void buttonClearFilter_Click(object sender, EventArgs e) => ClearFilters();

		private void emptyState_ActionClick(object sender, EventArgs e) => ClearFilters();

		private void dropDownColumns_DropDownOpening(object sender, EventArgs e)
		{
			GridHelper.FillColumnMenu(this.dropDownColumns, this.dataGridView, this.colName);
			Styles.Apply(this.dropDownColumns.DropDown, "menu");
		}

		private void buttonExport_Click(object sender, EventArgs e)
		{
			if (this.dataGridView.RowCount == 0)
			{
				Notify.Info("There are no contacts to export.");
				return;
			}

			CsvExport.Save(this.dataGridView, "contacts.csv");
		}

		private void dataGridView_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
		{
			if (e.RowIndex < 0)
				return;

			if (e.ColumnIndex == this.colLastContacted.Index && (e.Value as string) == "never")
				e.CellStyle.ForeColor = Rc.Subtle;
		}

		private void dataGridView_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
		{
			ContactRow row = GridHelper.RowAt<ContactRow>(this.dataGridView, e.RowIndex);
			if (row != null)
				Navigator.OpenContact(row.Id);
		}

		private void dataGridView_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e) => GridHelper.SelectOnRightClick(this.dataGridView, e);

		private void dataGridView_KeyDown(object sender, KeyEventArgs e)
		{
			ContactRow row = SelectedRow;
			if (row == null)
				return;

			if (e.KeyCode == Keys.Enter)
			{
				e.Handled = true;
				Navigator.OpenContact(row.Id);
			}
			else if (e.KeyCode == Keys.Delete)
			{
				e.Handled = true;
				DeleteContact(row);
			}
		}

		private void dataGridView_SelectionChanged(object sender, EventArgs e) => UpdateButtons();

		private void contextMenu_Opening(object sender, CancelEventArgs e) => e.Cancel = SelectedRow == null;

		private void menuOpen_Click(object sender, EventArgs e)
		{
			if (SelectedRow != null)
				Navigator.OpenContact(SelectedRow.Id);
		}

		private void menuLogCall_Click(object sender, EventArgs e)
		{
			ContactRow row = SelectedRow;
			if (row != null && LogActivityDialog.Show(row.Id, row.CompanyId, null, ActivityType.Call, null, "Call with " + row.FullName))
				RefreshData();
		}

		private void menuLogEmail_Click(object sender, EventArgs e)
		{
			ContactRow row = SelectedRow;
			if (row != null && LogActivityDialog.Show(row.Id, row.CompanyId, null, ActivityType.Email, null, "Email to " + row.FullName))
				RefreshData();
		}

		private void menuEdit_Click(object sender, EventArgs e)
		{
			ContactRow row = SelectedRow;
			if (row != null && ContactEditDialog.Edit(row.Id))
				RefreshData();
		}

		private void menuDelete_Click(object sender, EventArgs e)
		{
			ContactRow row = SelectedRow;
			if (row != null)
				DeleteContact(row);
		}

		#endregion
	}
}
