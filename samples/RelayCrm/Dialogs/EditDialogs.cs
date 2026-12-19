// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Services;

namespace RelayCrm.Dialogs
{
	/// <summary>
	///  The frame of the edit dialogs: the caption/field rows (<see cref="Fields"/>), the error provider and the Save and
	///  Cancel buttons at the bottom (Save is the accept button, the primary one).
	/// </summary>
	public abstract class EditDialog : Form
	{
		protected EditDialog(string name, string text, int width, int captionWidth, string saveText = "Save")
		{
			Ui.Dialog(this, text, new Size(width, 200));
			Name = name;
			this.Fields = new FieldTable("tableFields", captionWidth);
			this.ErrorProvider = new ErrorProvider { ContainerControl = this, BlinkStyle = ErrorBlinkStyle.NeverBlink };
			this.ButtonSave = Ui.Button("buttonSave", saveText, null, "primary", (s, e) => Save());
			this.ButtonCancel = Ui.Button("buttonCancel", "Cancel", null, "secondary");
			this.ButtonCancel.DialogResult = DialogResult.Cancel;
			AcceptButton = this.ButtonSave;
			CancelButton = this.ButtonCancel;
		}

		protected FieldTable Fields { get; }

		protected ErrorProvider ErrorProvider { get; }

		protected RcButton ButtonSave { get; }

		protected RcButton ButtonCancel { get; }

		/// <summary>Adds the rows and the buttons, and sizes the dialog to the rows.</summary>
		protected void Finish(params Control[] extraButtons)
		{
			Controls.Add(this.Fields);
			FlowLayoutPanel bar = Ui.ButtonBar("panelButtons", new Control[] { this.ButtonSave, this.ButtonCancel }.ToArray());
			foreach (Control extra in extraButtons)
			{
				// left-aligned (Delete): after the right-to-left buttons, pushed to the left edge.
				extra.Margin = new Padding(0);
				bar.Controls.Add(extra);
			}

			bar.Layout += (s, e) =>
			{
				foreach (Control extra in extraButtons)
					extra.Left = bar.Padding.Left;
			};
			Controls.Add(bar);
			ClientSize = new Size(ClientSize.Width, this.Fields.RowsHeight + 8 + bar.Height);
		}

		/// <summary>Clears the error of a control when its text changes.</summary>
		protected void ClearErrorOnChange(Control control) => control.TextChanged += (s, e) => this.ErrorProvider.SetError(control, "");

		protected bool Fail(Control control, string error)
		{
			this.ErrorProvider.SetError(control, error);
			control.Focus();
			return false;
		}

		protected abstract void Save();

		protected static int? NullIfZero(object value)
		{
			int id = value is int i ? i : 0;
			return id == 0 ? null : id;
		}

		protected static ComboBox Combo(string name, bool list = true) =>
			new() { Name = name, DropDownStyle = list ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown };

		protected static void Bind<T>(ComboBox combo, List<T> items, string display, string value)
		{
			combo.DisplayMember = display;
			combo.ValueMember = value;
			combo.DataSource = items;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.ErrorProvider.Dispose();
			base.Dispose(disposing);
		}
	}

	/// <summary>
	///  Creates or edits a contact: name, title, email (validated, with a duplicate warning), phone, company, lifecycle
	///  stage, lead source, owner and tags.
	/// </summary>
	public class ContactEditDialog : EditDialog
	{
		private int contactId;
		private readonly TextBox textBoxFirstName = new() { Name = "textBoxFirstName" };
		private readonly TextBox textBoxLastName = new() { Name = "textBoxLastName" };
		private readonly TextBox textBoxTitle = new() { Name = "textBoxTitle" };
		private readonly TextBox textBoxEmail = new() { Name = "textBoxEmail" };
		private readonly TextBox textBoxPhone = new() { Name = "textBoxPhone" };
		private readonly ComboBox comboBoxCompany = Combo("comboBoxCompany");
		private readonly ComboBox comboBoxStage = Combo("comboBoxStage");
		private readonly ComboBox comboBoxLeadSource = Combo("comboBoxLeadSource", false);
		private readonly ComboBox comboBoxOwner = Combo("comboBoxOwner");
		private readonly TextBox textBoxTags = new() { Name = "textBoxTags" };
		private readonly Label labelTagsHint = Ui.Label("labelTagsHint", "Separate tags with commas.", "caption");

		public ContactEditDialog()
			: base("ContactEditDialog", "New contact", 500, 130)
		{
			this.comboBoxStage.Items.AddRange(Enum.GetNames(typeof(LifecycleStage)));
			Fields.Add("&First name:", this.textBoxFirstName);
			Fields.Add("&Last name:", this.textBoxLastName);
			Fields.Add("&Job title:", this.textBoxTitle);
			Fields.Add("&Email:", this.textBoxEmail);
			Fields.Add("&Phone:", this.textBoxPhone, 200);
			Fields.Add("&Company:", this.comboBoxCompany);
			Fields.Add("Lifecycle &stage:", this.comboBoxStage, 200);
			Fields.Add("Lead s&ource:", this.comboBoxLeadSource, 200);
			Fields.Add("&Owner:", this.comboBoxOwner, 200);
			Fields.Add("&Tags:", this.textBoxTags);
			this.labelTagsHint.AutoSize = false;
			Fields.AddLine(this.labelTagsHint, 40);
			this.labelTagsHint.TextAlign = ContentAlignment.TopLeft;
			ClearErrorOnChange(this.textBoxFirstName);
			this.textBoxLastName.TextChanged += (s, e) => ErrorProvider.SetError(this.textBoxFirstName, "");
			ClearErrorOnChange(this.textBoxEmail);
			Finish();
		}

		/// <summary>Shows the dialog; returns true when the contact was saved.</summary>
		/// <param name="contactId">The contact to edit, or null for a new contact.</param>
		/// <param name="companyId">Company preselected for a new contact.</param>
		/// <summary>The dialog loaded and not shown (the screenshots of <see cref="Shots"/>).</summary>
		internal static Form Preview(int? contactId)
		{
			ContactEditDialog dialog = new();
			dialog.LoadData(contactId, null);
			return dialog;
		}

		public static bool Edit(int? contactId, int? companyId = null)
		{
			using ContactEditDialog dialog = new();
			if (!dialog.LoadData(contactId, companyId))
				return false;
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		private bool LoadData(int? contactId, int? companyId)
		{
			Contact contact = null;
			List<ListItem> companies = null;
			List<UserItem> users = null;
			List<string> tags = null;
			bool loaded = Notify.Try(() =>
			{
				companies = LookupService.Companies();
				users = LookupService.Users(activeOnly: true);
				tags = LookupService.Tags();
				if (contactId != null)
					contact = ContactService.Get(contactId.Value);
			}, "Loading the contact");

			if (!loaded)
				return false;
			if (contactId != null && contact == null)
			{
				Notify.Warning("The contact no longer exists.");
				return false;
			}

			companies.Insert(0, new ListItem(0, "(No company)"));
			Bind(this.comboBoxCompany, companies, "Text", "Id");

			// keep an inactive owner of an existing contact selectable.
			if (contact?.OwnerId != null && users.All(u => u.Id != contact.OwnerId))
			{
				UserItem owner = LookupService.User(contact.OwnerId.Value);
				if (owner != null)
					users.Add(owner);
			}

			users.Insert(0, new UserItem { Id = 0, Name = "(Unassigned)" });
			Bind(this.comboBoxOwner, users, "Name", "Id");

			this.comboBoxLeadSource.Items.AddRange(LookupService.LeadSources);
			this.labelTagsHint.Text = "Separate tags with commas." + (tags.Count == 0 ? "" : " Existing tags: " + string.Join(", ", tags));

			if (contact == null)
			{
				Text = "New contact";
				this.comboBoxStage.SelectedIndex = (int)LifecycleStage.Lead;
				this.comboBoxCompany.SelectedValue = companyId ?? 0;
				this.comboBoxOwner.SelectedValue = CurrentUser.IsSignedIn ? CurrentUser.Id : 0;
			}
			else
			{
				this.contactId = contact.Id;
				Text = "Edit contact";
				this.textBoxFirstName.Text = contact.FirstName ?? "";
				this.textBoxLastName.Text = contact.LastName ?? "";
				this.textBoxTitle.Text = contact.Title ?? "";
				this.textBoxEmail.Text = contact.Email ?? "";
				this.textBoxPhone.Text = contact.Phone ?? "";
				this.textBoxTags.Text = contact.Tags ?? "";
				this.comboBoxStage.SelectedIndex = (int)contact.Stage;
				this.comboBoxLeadSource.Text = contact.LeadSource ?? "";
				this.comboBoxCompany.SelectedValue = contact.CompanyId ?? 0;
				this.comboBoxOwner.SelectedValue = contact.OwnerId ?? 0;
			}

			return true;
		}

		protected override void Save()
		{
			if (!ContactService.HasName(this.textBoxFirstName.Text, this.textBoxLastName.Text))
			{
				Fail(this.textBoxFirstName, "Enter a first or last name.");
				return;
			}

			string email = this.textBoxEmail.Text.Trim();
			if (!ContactService.IsValidEmail(email))
			{
				Fail(this.textBoxEmail, "Enter a valid email address, like name@company.com.");
				return;
			}

			string usedBy = null;
			if (!Notify.Try(() => usedBy = ContactService.EmailUsedBy(email, this.contactId == 0 ? null : this.contactId), "Checking the email"))
				return;
			if (usedBy != null
				&& !ConfirmDialog.Ask("Email already in use", usedBy.Trim() + " already uses " + email + ". Save this contact anyway?", "Save anyway"))
			{
				this.textBoxEmail.Focus();
				return;
			}

			Contact contact = new()
			{
				Id = this.contactId,
				FirstName = this.textBoxFirstName.Text,
				LastName = this.textBoxLastName.Text,
				Title = this.textBoxTitle.Text,
				Email = email,
				Phone = this.textBoxPhone.Text,
				CompanyId = NullIfZero(this.comboBoxCompany.SelectedValue),
				Stage = (LifecycleStage)Math.Max(0, this.comboBoxStage.SelectedIndex),
				LeadSource = this.comboBoxLeadSource.Text,
				OwnerId = NullIfZero(this.comboBoxOwner.SelectedValue),
				Tags = this.textBoxTags.Text,
			};

			if (Notify.Try(() => ContactService.Save(contact), "Saving the contact"))
			{
				Notify.Success(this.contactId == 0 ? "Contact created." : "Contact saved.");
				DialogResult = DialogResult.OK;
			}
		}
	}

	/// <summary>
	///  Creates or edits a company: name (required, unique warning), industry, size, website, phone, address, city,
	///  country, annual revenue, tags and owner.
	/// </summary>
	public class CompanyEditDialog : EditDialog
	{
		private int? companyId;
		private readonly TextBox textBoxName = new() { Name = "textBoxName" };
		private readonly Label labelNameWarning = Ui.Label("labelNameWarning", "A company with this name already exists.", "caption");
		private readonly ComboBox comboIndustry = Combo("comboIndustry", false);
		private readonly ComboBox comboSize = Combo("comboSize");
		private readonly TextBox textBoxWebsite = new() { Name = "textBoxWebsite" };
		private readonly TextBox textBoxPhone = new() { Name = "textBoxPhone" };
		private readonly TextBox textBoxAddress = new() { Name = "textBoxAddress" };
		private readonly TextBox textBoxCity = new() { Name = "textBoxCity" };
		private readonly TextBox textBoxCountry = new() { Name = "textBoxCountry" };
		private readonly NumericUpDown numericRevenue = new() { Name = "numericRevenue", Maximum = 2000000000, Increment = 10000, ThousandsSeparator = true };
		private readonly ComboBox comboOwner = Combo("comboOwner");
		private readonly CheckedListBox checkedListTags = new() { Name = "checkedListTags", CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };

		public CompanyEditDialog()
			: base("CompanyEditDialog", "New company", 520, 150)
		{
			Fields.Add("&Name:", this.textBoxName);
			this.labelNameWarning.ForeColor = ToneColors.Warning;
			this.labelNameWarning.Visible = false;
			Fields.AddLine(this.labelNameWarning, 22);
			Fields.Add("&Industry:", this.comboIndustry, 220);
			Fields.Add("Si&ze:", this.comboSize, 140);
			Fields.Add("&Website:", this.textBoxWebsite);
			Fields.Add("&Phone:", this.textBoxPhone, 200);
			Fields.Add("&Address:", this.textBoxAddress);
			Fields.Add("&City:", this.textBoxCity, 200);
			Fields.Add("Co&untry:", this.textBoxCountry, 200);
			Fields.Add("Annual &revenue ($):", this.numericRevenue, 170);
			Fields.Add("&Owner:", this.comboOwner, 200);
			Fields.Add("&Tags:", this.checkedListTags, 0, 104);
			this.textBoxName.TextChanged += (s, e) =>
			{
				ErrorProvider.SetError(this.textBoxName, "");
				this.labelNameWarning.Visible = false;
			};
			this.textBoxName.Leave += (s, e) => CheckDuplicate();
			Finish();
		}

		/// <summary>Shows the dialog for a new company (null) or an existing one; returns true when it was saved.</summary>
		internal static Form Preview(int? companyId)
		{
			CompanyEditDialog dialog = new();
			dialog.LoadCompany(companyId);
			return dialog;
		}

		public static bool Edit(int? companyId)
		{
			using CompanyEditDialog dialog = new();
			if (!dialog.LoadCompany(companyId))
				return false;
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		private bool LoadCompany(int? id)
		{
			this.companyId = id;
			List<UserItem> users = null;
			List<string> tags = null;
			Company company = null;
			bool loaded = Notify.Try(() =>
			{
				users = LookupService.Users(activeOnly: true);
				tags = LookupService.Tags();
				if (id != null)
					company = CompanyService.Get(id.Value);
			}, "Loading the company");
			if (!loaded)
				return false;

			if (id != null && company == null)
			{
				Notify.Warning("The company no longer exists.");
				return false;
			}

			// keep an inactive owner selectable on the companies they still own.
			if (company?.OwnerId != null && users.All(u => u.Id != company.OwnerId))
			{
				UserItem owner = LookupService.User(company.OwnerId.Value);
				if (owner != null)
					users.Add(owner);
			}

			this.comboIndustry.Items.AddRange(LookupService.Industries);
			this.comboSize.Items.AddRange(LookupService.CompanySizes);
			Bind(this.comboOwner, users, "Name", "Id");

			string[] selectedTags = RelayCrm.Text.Tags(company?.Tags);
			foreach (string tag in tags.Union(selectedTags, StringComparer.OrdinalIgnoreCase))
				this.checkedListTags.Items.Add(tag, selectedTags.Contains(tag, StringComparer.OrdinalIgnoreCase));

			if (company == null)
			{
				Text = "New company";
				this.comboOwner.SelectedValue = CurrentUser.Id;
			}
			else
			{
				Text = "Edit company";
				this.textBoxName.Text = company.Name;
				this.comboIndustry.Text = company.Industry;
				this.comboSize.SelectedItem = company.Size;
				this.textBoxWebsite.Text = company.Website;
				this.textBoxPhone.Text = company.Phone;
				this.textBoxAddress.Text = company.Address;
				this.textBoxCity.Text = company.City;
				this.textBoxCountry.Text = company.Country;
				this.numericRevenue.Value = Math.Min(this.numericRevenue.Maximum, Math.Max(0, company.AnnualRevenue));
				if (company.OwnerId != null)
					this.comboOwner.SelectedValue = company.OwnerId.Value;
				else
					this.comboOwner.SelectedIndex = -1;
			}

			ErrorProvider.SetError(this.textBoxName, "");
			this.labelNameWarning.Visible = false;
			return true;
		}

		private bool CheckDuplicate()
		{
			bool exists = false;
			Notify.Try(() => exists = CompanyService.NameExists(this.textBoxName.Text, this.companyId), "Checking the name");
			this.labelNameWarning.Visible = exists;
			return exists;
		}

		protected override void Save()
		{
			string name = this.textBoxName.Text.Trim();
			if (name.Length == 0)
			{
				Fail(this.textBoxName, "Enter the company name.");
				return;
			}

			if (CheckDuplicate() && !ConfirmDialog.Ask("Duplicate name", "A company named \"" + name + "\" already exists. Save anyway?", "Save"))
				return;

			string website = this.textBoxWebsite.Text.Trim();
			if (website.Length > 0 && !website.Contains("://", StringComparison.Ordinal))
				website = "https://" + website;

			Company values = new()
			{
				Id = this.companyId ?? 0,
				Name = name,
				Industry = this.comboIndustry.Text.Trim(),
				Size = this.comboSize.SelectedItem as string,
				Website = website,
				Phone = this.textBoxPhone.Text.Trim(),
				Address = this.textBoxAddress.Text.Trim(),
				City = this.textBoxCity.Text.Trim(),
				Country = this.textBoxCountry.Text.Trim(),
				AnnualRevenue = this.numericRevenue.Value,
				Tags = string.Join(",", this.checkedListTags.CheckedItems.Cast<string>()),
				OwnerId = this.comboOwner.SelectedValue is int ownerId ? ownerId : null,
			};

			if (Notify.Try(() => CompanyService.Save(values), "Saving the company"))
			{
				Notify.Success(this.companyId == null ? "Company created." : "Company saved.");
				DialogResult = DialogResult.OK;
			}
		}
	}

	/// <summary>Creates or edits a deal: title, company, primary contact, amount, stage, expected close date and owner.</summary>
	public class DealEditDialog : EditDialog
	{
		private DealInput deal;
		private List<StageItem> stages;
		private bool loading;
		private readonly TextBox textBoxTitle = new() { Name = "textBoxTitle" };
		private readonly ComboBox comboBoxCompany = Combo("comboBoxCompany");
		private readonly ComboBox comboBoxContact = Combo("comboBoxContact");
		private readonly NumericUpDown numericAmount = new() { Name = "numericAmount", Maximum = 100000000, Increment = 1000, ThousandsSeparator = true };
		private readonly ComboBox comboBoxStage = Combo("comboBoxStage");
		private readonly DateTimePicker dateTimePickerClose = new() { Name = "dateTimePickerClose", Format = DateTimePickerFormat.Short };
		private readonly ComboBox comboBoxOwner = Combo("comboBoxOwner");

		public DealEditDialog()
			: base("DealEditDialog", "Deal", 520, 140)
		{
			Fields.Add("Deal &title:", this.textBoxTitle);
			Fields.Add("&Company:", this.comboBoxCompany);
			Fields.Add("Primary c&ontact:", this.comboBoxContact);
			Fields.Add("&Amount (USD):", this.numericAmount, 170);
			Fields.Add("&Stage:", this.comboBoxStage, 200);
			Fields.Add("&Expected close:", this.dateTimePickerClose, 170);
			Fields.Add("O&wner:", this.comboBoxOwner, 200);
			ClearErrorOnChange(this.textBoxTitle);
			this.numericAmount.ValueChanged += (s, e) => ErrorProvider.SetError(this.numericAmount, "");
			this.comboBoxCompany.SelectedIndexChanged += comboBoxCompany_SelectedIndexChanged;
			Finish();
		}

		/// <summary>Shows the dialog; returns true when the deal was saved.</summary>
		/// <param name="dealId">The deal to edit, or null for a new deal.</param>
		/// <param name="companyId">Company preselected for a new deal.</param>
		/// <param name="contactId">Primary contact preselected for a new deal.</param>
		internal static Form Preview(int? dealId)
		{
			DealEditDialog dialog = new();
			dialog.LoadDeal(dealId, null, null);
			return dialog;
		}

		public static bool Edit(int? dealId, int? companyId = null, int? contactId = null)
		{
			using DealEditDialog dialog = new();
			if (!dialog.LoadDeal(dealId, companyId, contactId))
				return false;

			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		private bool LoadDeal(int? dealId, int? companyId, int? contactId)
		{
			return Notify.Try(() =>
			{
				this.stages = LookupService.Stages();

				if (dealId != null)
				{
					this.deal = DealService.Get(dealId.Value) ?? throw new InvalidOperationException("The deal no longer exists.");
				}
				else
				{
					// a new deal with the company of its contact, in the first stage, owned by the current user.
					if (companyId == null && contactId != null)
						companyId = DealService.CompanyOfContact(contactId.Value);

					StageItem first = this.stages.FirstOrDefault(s => !s.IsWon && !s.IsLost) ?? this.stages.First();
					this.deal = new DealInput
					{
						CompanyId = companyId,
						PrimaryContactId = contactId,
						StageId = first.Id,
						ExpectedCloseDate = DateTime.Today.AddDays(30),
						OwnerId = CurrentUser.IsSignedIn ? CurrentUser.Id : null,
					};
				}

				this.loading = true;
				try
				{
					Text = dealId == null ? "New deal" : "Edit deal";
					ButtonSave.Text = dealId == null ? "Create deal" : "Save";
					Ui.FitButton(ButtonSave);

					List<ListItem> companies = LookupService.Companies();
					companies.Insert(0, new ListItem(0, "(No company)"));
					Bind(this.comboBoxCompany, companies, "Text", "Id");
					this.comboBoxCompany.SelectedValue = this.deal.CompanyId ?? 0;

					LoadContacts();
					this.comboBoxContact.SelectedValue = this.deal.PrimaryContactId ?? 0;
					if (this.comboBoxContact.SelectedIndex < 0)
						this.comboBoxContact.SelectedIndex = 0;

					Bind(this.comboBoxStage, this.stages, "Name", "Id");
					this.comboBoxStage.SelectedValue = this.deal.StageId;

					// active users, plus the current owner when inactive.
					List<ListItem> users = LookupService.Users().Where(u => u.Active || u.Id == this.deal.OwnerId)
						.Select(u => new ListItem(u.Id, u.Name)).ToList();
					users.Insert(0, new ListItem(0, "(Unassigned)"));
					Bind(this.comboBoxOwner, users, "Text", "Id");
					this.comboBoxOwner.SelectedValue = this.deal.OwnerId ?? 0;

					this.textBoxTitle.Text = this.deal.Title ?? "";
					this.numericAmount.Value = Math.Min(this.numericAmount.Maximum, Math.Max(0, this.deal.Amount));
					this.dateTimePickerClose.Value = this.deal.ExpectedCloseDate == default ? DateTime.Today.AddDays(30) : this.deal.ExpectedCloseDate;
				}
				finally
				{
					this.loading = false;
				}
			}, "Loading the deal");
		}

		private static int? SelectedId(ComboBox combo) => NullIfZero(combo.SelectedValue);

		private void LoadContacts()
		{
			int? companyId = SelectedId(this.comboBoxCompany);
			List<ListItem> contacts = companyId == null ? LookupService.Contacts() : LookupService.Contacts(companyId);
			contacts.Insert(0, new ListItem(0, "(No contact)"));
			Bind(this.comboBoxContact, contacts, "Text", "Id");
		}

		private void comboBoxCompany_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (this.loading)
				return;

			// keep the contact when it belongs to the new company.
			int? contactId = SelectedId(this.comboBoxContact);
			Notify.Try(LoadContacts, "Loading the contacts");
			this.comboBoxContact.SelectedValue = contactId ?? 0;
			if (this.comboBoxContact.SelectedIndex < 0)
				this.comboBoxContact.SelectedIndex = 0;
		}

		protected override void Save()
		{
			string title = this.textBoxTitle.Text.Trim();
			if (title.Length == 0)
			{
				Fail(this.textBoxTitle, "Enter a title.");
				return;
			}

			if (this.numericAmount.Value <= 0)
			{
				Fail(this.numericAmount, "The amount must be greater than zero.");
				return;
			}

			if (this.comboBoxStage.SelectedItem is not StageItem stage)
			{
				ErrorProvider.SetError(this.comboBoxStage, "Pick a stage.");
				return;
			}

			// moving the deal to Lost asks why.
			string lostReason = this.deal.LostReason;
			if (stage.IsLost && (stage.Id != this.deal.StageId || string.IsNullOrEmpty(lostReason)))
			{
				lostReason = LostReasonDialog.Ask(title);
				if (lostReason == null)
					return;
			}

			bool wasWon = this.deal.Id != null && this.stages.Any(s => s.Id == this.deal.StageId && s.IsWon);

			this.deal.Title = title;
			this.deal.CompanyId = SelectedId(this.comboBoxCompany);
			this.deal.PrimaryContactId = SelectedId(this.comboBoxContact);
			this.deal.Amount = this.numericAmount.Value;
			this.deal.StageId = stage.Id;
			this.deal.ExpectedCloseDate = this.dateTimePickerClose.Value.Date;
			this.deal.OwnerId = SelectedId(this.comboBoxOwner);
			this.deal.LostReason = lostReason;

			bool isNew = this.deal.Id == null;
			if (Notify.Try(() => this.deal.Id = DealService.Save(this.deal), "Saving the deal"))
			{
				if (stage.IsWon && !wasWon)
					Notify.Success("Deal won: " + title + " · " + Fmt.Money(this.deal.Amount));
				else
					Notify.Success(isNew ? "Deal created." : "Deal saved.");

				DialogResult = DialogResult.OK;
			}
		}
	}

	/// <summary>Creates or edits a task: title, due date, priority, assignee, status and the record it relates to.</summary>
	public class TaskEditDialog : EditDialog
	{
		private int? taskId;
		private int? contactId;
		private int? companyId;
		private int? dealId;
		private readonly TextBox textBoxTitle = new() { Name = "textBoxTitle" };
		private readonly DateTimePicker dateTimePickerDue = new() { Name = "dateTimePickerDue", Format = DateTimePickerFormat.Short };
		private readonly ComboBox comboBoxPriority = Combo("comboBoxPriority");
		private readonly ComboBox comboBoxAssignee = Combo("comboBoxAssignee");
		private readonly ComboBox comboBoxStatus = Combo("comboBoxStatus");
		private readonly Label labelStatus;
		private readonly Label labelRelated = Ui.Label("labelRelated", "Not related to a record", "caption");
		private readonly RcButton buttonDelete;

		public TaskEditDialog()
			: base("TaskEditDialog", "New task", 480, 100)
		{
			this.comboBoxPriority.Items.AddRange(Enum.GetNames(typeof(TaskPriority)));
			this.comboBoxStatus.Items.AddRange(Enum.GetNames(typeof(CrmTaskStatus)));
			Fields.Add("&Title:", this.textBoxTitle);
			Fields.Add("&Due date:", this.dateTimePickerDue, 160);
			Fields.Add("&Priority:", this.comboBoxPriority, 160);
			Fields.Add("&Assignee:", this.comboBoxAssignee, 220);
			this.labelStatus = Fields.Add("&Status:", this.comboBoxStatus, 160);
			this.labelRelated.AutoSize = false;
			Fields.AddLine(this.labelRelated, 30);
			ClearErrorOnChange(this.textBoxTitle);
			this.buttonDelete = Ui.Button("buttonDelete", "Delete", "trash", "secondary", buttonDelete_Click);
			this.buttonDelete.Visible = false;
			Finish(this.buttonDelete);
		}

		/// <summary>
		///  Shows the dialog to create (<paramref name="taskId"/> null) or edit a task; returns true when it was saved or deleted.
		/// </summary>
		internal static Form Preview(int? taskId)
		{
			TaskEditDialog dialog = new();
			dialog.LoadTask(taskId, null, null, null);
			return dialog;
		}

		public static bool Edit(int? taskId, int? contactId = null, int? companyId = null, int? dealId = null)
		{
			using TaskEditDialog dialog = new();
			if (!dialog.LoadTask(taskId, contactId, companyId, dealId))
				return false;

			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		private bool LoadTask(int? taskId, int? contactId, int? companyId, int? dealId)
		{
			CrmTask task = null;
			bool loaded = Notify.Try(() =>
			{
				task = taskId == null ? null : TaskService.Load(taskId.Value);
				if (task != null)
				{
					contactId = task.ContactId;
					companyId = task.CompanyId;
					dealId = task.DealId;
				}

				int? assigneeId = task?.AssigneeId ?? (CurrentUser.IsSignedIn ? CurrentUser.Id : null);
				foreach (UserItem user in LookupService.Users().Where(u => u.Active || u.Id == assigneeId))
				{
					int index = this.comboBoxAssignee.Items.Add(user);
					if (user.Id == assigneeId)
						this.comboBoxAssignee.SelectedIndex = index;
				}

				this.labelRelated.Text = DescribeRelated(contactId, companyId, dealId);
			}, "Loading the task");

			if (!loaded)
				return false;

			if (taskId != null && task == null)
			{
				Notify.Warning("The task no longer exists.");
				return false;
			}

			this.taskId = taskId;
			this.contactId = contactId;
			this.companyId = companyId;
			this.dealId = dealId;

			if (task == null)
			{
				Text = "New task";
				this.dateTimePickerDue.Value = DateTime.Today.AddDays(1);
				this.comboBoxPriority.SelectedIndex = (int)TaskPriority.Normal;
				this.comboBoxStatus.SelectedIndex = (int)CrmTaskStatus.Open;
				this.comboBoxStatus.Visible = false;
				this.labelStatus.Visible = false;
			}
			else
			{
				Text = "Edit task";
				this.textBoxTitle.Text = task.Title;
				this.dateTimePickerDue.Value = task.DueDate;
				this.comboBoxPriority.SelectedIndex = (int)task.Priority;
				this.comboBoxStatus.SelectedIndex = (int)task.Status;
				this.buttonDelete.Visible = true;
			}

			return true;
		}

		private static string DescribeRelated(int? contactId, int? companyId, int? dealId)
		{
			string text = TaskService.DescribeRelated(contactId, companyId, dealId);
			return text.Length == 0 ? "Not related to a record" : "Related to " + text;
		}

		protected override void Save()
		{
			string title = this.textBoxTitle.Text.Trim();
			if (title.Length == 0)
			{
				Fail(this.textBoxTitle, "Enter a title.");
				return;
			}

			CrmTask task = new()
			{
				Id = this.taskId ?? 0,
				Title = title,
				DueDate = this.dateTimePickerDue.Value.Date,
				Priority = (TaskPriority)Math.Max(0, this.comboBoxPriority.SelectedIndex),
				Status = (CrmTaskStatus)Math.Max(0, this.comboBoxStatus.SelectedIndex),
				AssigneeId = (this.comboBoxAssignee.SelectedItem as UserItem)?.Id,
				ContactId = this.contactId,
				CompanyId = this.companyId,
				DealId = this.dealId,
			};

			if (Notify.Try(() => TaskService.Save(task), "Saving the task"))
			{
				Notify.Success(this.taskId == null ? "Task created." : "Task saved.");
				Navigator.RefreshBadges();
				DialogResult = DialogResult.OK;
			}
		}

		private void buttonDelete_Click(object sender, EventArgs e)
		{
			if (this.taskId == null || !ConfirmDialog.Ask("Delete task", "Delete \"" + this.textBoxTitle.Text.Trim() + "\"? This cannot be undone.", "Delete"))
				return;

			if (Notify.Try(() => TaskService.Delete(this.taskId.Value), "Deleting the task"))
			{
				Notify.Success("Task deleted.");
				Navigator.RefreshBadges();
				DialogResult = DialogResult.OK;
			}
		}
	}

	/// <summary>
	///  Logs a call, email, meeting or note, prefilled with the record it relates to. Used by contacts, companies,
	///  deals and activities.
	/// </summary>
	public class LogActivityDialog : EditDialog
	{
		private int? contactId;
		private int? companyId;
		private int? dealId;
		private readonly RadioButton radioCall = Radio("radioCall", "&Call");
		private readonly RadioButton radioEmail = Radio("radioEmail", "&Email");
		private readonly RadioButton radioMeeting = Radio("radioMeeting", "&Meeting");
		private readonly RadioButton radioNote = Radio("radioNote", "&Note");
		private readonly TextBox textBoxSubject = new() { Name = "textBoxSubject" };
		private readonly DateTimePicker dateTimePickerDate = new() { Name = "dateTimePickerDate", Format = DateTimePickerFormat.Custom, CustomFormat = "ddd, MMM d, yyyy   HH:mm" };
		private readonly NumericUpDown numericDuration = new() { Name = "numericDuration", Maximum = 600, Increment = 15 };
		private readonly TextBox textBoxBody = new() { Name = "textBoxBody", Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
		private readonly Label labelRelated = Ui.Label("labelRelated", "Related to", "caption");

		public LogActivityDialog()
			: base("LogActivityDialog", "Log activity", 500, 100)
		{
			// the Type group box of the Wisej dialog: the four radio buttons in a row.
			FlowLayoutPanel panelType = new() { Name = "groupBoxType", AutoSize = false, Height = 32, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
			panelType.Controls.AddRange(new Control[] { this.radioCall, this.radioEmail, this.radioMeeting, this.radioNote });
			foreach (RadioButton radio in TypeButtons)
				radio.CheckedChanged += radioType_CheckedChanged;

			FlowLayoutPanel panelDuration = new() { Name = "panelDuration", AutoSize = false, Height = 32, WrapContents = false, BackColor = Color.Transparent };
			this.numericDuration.Width = 80;
			this.numericDuration.Margin = new Padding(0, 2, 8, 0);
			Label labelMinutes = Ui.Label("labelMinutes", "minutes", "muted");
			labelMinutes.Margin = new Padding(0, 8, 0, 0);
			panelDuration.Controls.Add(this.numericDuration);
			panelDuration.Controls.Add(labelMinutes);

			Fields.Add("Type:", panelType);
			Fields.Add("&Subject:", this.textBoxSubject);
			Fields.Add("&Date:", this.dateTimePickerDate, 240);
			Fields.Add("D&uration:", panelDuration);
			Fields.Add("N&otes:", this.textBoxBody, 0, 120);
			this.labelRelated.AutoSize = false;
			Fields.AddLine(this.labelRelated, 30);
			ClearErrorOnChange(this.textBoxSubject);
			Finish();
		}

		private static RadioButton Radio(string name, string text) =>
			new() { Name = name, Text = text, AutoSize = true, Margin = new Padding(0, 2, 18, 0), Font = Rc.Body };

		/// <summary>Shows the dialog; returns true when an activity was logged.</summary>
		/// <param name="contactId">Related contact, or null.</param>
		/// <param name="companyId">Related company, or null.</param>
		/// <param name="dealId">Related deal, or null.</param>
		/// <param name="type">Preselected type.</param>
		/// <param name="date">Preselected date and time (a calendar day).</param>
		/// <param name="subject">Prefilled subject.</param>
		/// <param name="body">Prefilled notes (e.g. an email draft).</param>
		public static bool Show(int? contactId = null, int? companyId = null, int? dealId = null,
			ActivityType type = ActivityType.Call, DateTime? date = null, string subject = null, string body = null)
		{
			using LogActivityDialog dialog = Preview(contactId, companyId, dealId, type, date, subject, body);
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		/// <summary>The dialog prefilled and not shown (<see cref="Show"/>, the screenshots of <see cref="Shots"/>).</summary>
		internal static LogActivityDialog Preview(int? contactId = null, int? companyId = null, int? dealId = null,
			ActivityType type = ActivityType.Call, DateTime? date = null, string subject = null, string body = null)
		{
			LogActivityDialog dialog = new();
			dialog.contactId = contactId;
			dialog.companyId = companyId;
			dialog.dealId = dealId;
			dialog.SelectedType = type;
			dialog.dateTimePickerDate.Value = date ?? DateTime.Now;
			dialog.textBoxSubject.Text = subject ?? "";
			dialog.textBoxBody.Text = body ?? "";
			Notify.Try(() => dialog.labelRelated.Text = dialog.DescribeRelated(), "Loading the related records");
			dialog.UpdateDuration();
			return dialog;
		}

		private string DescribeRelated()
		{
			List<string> parts = new();
			using (IUnitOfWork uow = Store.Open())
			{
				if (this.contactId != null)
					parts.Add(uow.Contacts.Query().Where(c => c.Id == this.contactId).Select(c => c.FirstName + " " + c.LastName).FirstOrDefault());
				if (this.companyId != null)
					parts.Add(uow.Companies.Query().Where(c => c.Id == this.companyId).Select(c => c.Name).FirstOrDefault());
				if (this.dealId != null)
					parts.Add(uow.Deals.Query().Where(d => d.Id == this.dealId).Select(d => d.Title).FirstOrDefault());
			}

			parts.RemoveAll(string.IsNullOrEmpty);
			return parts.Count == 0 ? "Not related to a record" : "Related to " + string.Join(" · ", parts);
		}

		private RadioButton[] TypeButtons => new[] { this.radioCall, this.radioEmail, this.radioMeeting, this.radioNote };

		private ActivityType SelectedType
		{
			get => (ActivityType)Math.Max(0, Array.FindIndex(TypeButtons, b => b.Checked));
			set => TypeButtons[(int)value].Checked = true;
		}

		private void UpdateDuration()
		{
			bool hasDuration = SelectedType is ActivityType.Call or ActivityType.Meeting;
			this.numericDuration.Enabled = hasDuration;
			if (hasDuration && this.numericDuration.Value == 0)
				this.numericDuration.Value = SelectedType == ActivityType.Meeting ? 60 : 30;
			if (!hasDuration)
				this.numericDuration.Value = 0;
		}

		private void radioType_CheckedChanged(object sender, EventArgs e)
		{
			if (((RadioButton)sender).Checked)
				UpdateDuration();
		}

		protected override void Save()
		{
			string subject = this.textBoxSubject.Text.Trim();
			if (subject.Length == 0)
			{
				Fail(this.textBoxSubject, "Enter a subject.");
				return;
			}

			bool saved = Notify.Try(() => ActivityLogService.Log(
				SelectedType, subject, this.textBoxBody.Text.Trim(), this.dateTimePickerDate.Value,
				(int)this.numericDuration.Value, this.contactId, this.companyId, this.dealId), "Saving the activity");

			if (saved)
			{
				Notify.Success(SelectedType + " logged.");
				DialogResult = DialogResult.OK;
			}
		}
	}
}
