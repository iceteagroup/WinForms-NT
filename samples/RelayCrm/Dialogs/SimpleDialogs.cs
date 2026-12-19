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
	///  Asks the user to confirm an action ("Delete contact?"), with the action as the button text. The Wisej app shows
	///  the theme icon of the warning message box; here it is the warning glyph in the warning color.
	/// </summary>
	public class ConfirmDialog : Form
	{
		private readonly Label labelMessage;
		private readonly RcButton buttonOk;

		public ConfirmDialog()
		{
			Ui.Dialog(this, "Confirm", new Size(440, 160));
			Name = "ConfirmDialog";

			PictureBox pictureIcon = new() { Name = "pictureIcon", Location = new Point(20, 20), Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.Transparent };
			pictureIcon.Image = Glyphs.Image("exclamation-triangle", 28, ToneColors.Warning);
			this.labelMessage = Ui.Label("labelMessage", "Are you sure?", "text");
			this.labelMessage.AutoSize = false;
			this.labelMessage.TextAlign = ContentAlignment.TopLeft;
			this.labelMessage.Bounds = new Rectangle(68, 22, 352, 72);

			this.buttonOk = Ui.Button("buttonOk", "OK", null, "primary");
			this.buttonOk.DialogResult = DialogResult.OK;
			RcButton buttonCancel = Ui.Button("buttonCancel", "Cancel", null, "secondary");
			buttonCancel.DialogResult = DialogResult.Cancel;
			AcceptButton = this.buttonOk;
			CancelButton = buttonCancel;

			Controls.Add(this.labelMessage);
			Controls.Add(pictureIcon);
			Controls.Add(Ui.ButtonBar("panelButtons", this.buttonOk, buttonCancel));
		}

		/// <summary>Shows the dialog and returns true when the user confirms.</summary>
		public static bool Ask(string title, string message, string confirmText = "OK")
		{
			using ConfirmDialog dialog = Preview(title, message, confirmText);
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		internal static ConfirmDialog Preview(string title, string message, string confirmText = "OK")
		{
			ConfirmDialog dialog = new();
			dialog.Text = title;
			dialog.labelMessage.Text = message;
			dialog.buttonOk.Text = confirmText;
			Ui.FitButton(dialog.buttonOk);
			return dialog;
		}
	}

	/// <summary>Asks why a deal was lost, when it is dropped on the Lost stage or saved in it.</summary>
	public class LostReasonDialog : Form
	{
		/// <summary>Common reasons offered in the list; any other text can be typed.</summary>
		public static readonly string[] CommonReasons =
		{
			"Price too high",
			"Chose a competitor",
			"No budget",
			"No decision / went silent",
			"Bad timing",
			"Missing features",
		};

		private readonly Label labelMessage;
		private readonly ComboBox comboBoxReason;
		private readonly ErrorProvider errorProvider;

		public LostReasonDialog()
		{
			Ui.Dialog(this, "Deal lost", new Size(440, 180));
			Name = "LostReasonDialog";
			this.errorProvider = new ErrorProvider { ContainerControl = this, BlinkStyle = ErrorBlinkStyle.NeverBlink };

			this.labelMessage = Ui.Label("labelMessage", "Why was the deal lost?", "text");
			this.labelMessage.AutoSize = false;
			this.labelMessage.Dock = DockStyle.Fill;

			this.comboBoxReason = new ComboBox { Name = "comboBoxReason" };
			this.comboBoxReason.Items.AddRange(CommonReasons);
			this.comboBoxReason.TextChanged += (s, e) => this.errorProvider.SetError(this.comboBoxReason, "");

			FieldTable table = new("tableFields", 100);
			table.RowCount = 1;
			table.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
			table.Controls.Add(this.labelMessage, 0, 0);
			table.SetColumnSpan(this.labelMessage, 2);
			table.Add("Lost &reason:", this.comboBoxReason, 280);

			RcButton buttonSave = Ui.Button("buttonSave", "Mark as lost", null, "primary", buttonSave_Click);
			RcButton buttonCancel = Ui.Button("buttonCancel", "Cancel", null, "secondary");
			buttonCancel.DialogResult = DialogResult.Cancel;
			AcceptButton = buttonSave;
			CancelButton = buttonCancel;

			Controls.Add(table);
			Controls.Add(Ui.ButtonBar("panelButtons", buttonSave, buttonCancel));
		}

		/// <summary>Asks the lost reason of a deal; returns the reason, or null when cancelled.</summary>
		internal static Form Preview(string dealTitle)
		{
			LostReasonDialog dialog = new();
			dialog.labelMessage.Text = "Why was \"" + dealTitle + "\" lost?";
			return dialog;
		}

		public static string Ask(string dealTitle)
		{
			using LostReasonDialog dialog = new();
			dialog.labelMessage.Text = "Why was \"" + dealTitle + "\" lost?";
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK ? dialog.comboBoxReason.Text.Trim() : null;
		}

		private void buttonSave_Click(object sender, EventArgs e)
		{
			if (this.comboBoxReason.Text.Trim().Length == 0)
			{
				this.errorProvider.SetError(this.comboBoxReason, "Enter or pick a reason.");
				this.comboBoxReason.Focus();
				return;
			}

			DialogResult = DialogResult.OK;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.errorProvider.Dispose();
			base.Dispose(disposing);
		}
	}

	/// <summary>Invites a user: creates the user with a name, an email and a role.</summary>
	public class InviteUserDialog : Form
	{
		private readonly TextBox textBoxName;
		private readonly TextBox textBoxEmail;
		private readonly ComboBox comboBoxRole;
		private readonly ErrorProvider errorProvider;

		public InviteUserDialog()
		{
			Ui.Dialog(this, "Invite user", new Size(460, 300));
			Name = "InviteUserDialog";
			this.errorProvider = new ErrorProvider { ContainerControl = this, BlinkStyle = ErrorBlinkStyle.NeverBlink };

			Label labelIntro = Ui.Label("labelIntro", "The new user can sign in right away. Their records and tasks start empty.", "muted");
			labelIntro.AutoSize = false;
			labelIntro.Dock = DockStyle.Fill;

			this.textBoxName = new TextBox { Name = "textBoxName" };
			this.textBoxEmail = new TextBox { Name = "textBoxEmail" };
			this.comboBoxRole = new ComboBox { Name = "comboBoxRole", DropDownStyle = ComboBoxStyle.DropDownList };
			this.comboBoxRole.Items.AddRange(Enum.GetNames(typeof(UserRole)));
			this.textBoxName.TextChanged += textBox_TextChanged;
			this.textBoxEmail.TextChanged += textBox_TextChanged;

			Label labelRoleHint = Ui.Label("labelRoleHint", "Sales see their own records; Managers and Admins see all.", "caption");

			FieldTable table = new("tableFields", 80);
			table.RowCount = 1;
			table.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
			table.Controls.Add(labelIntro, 0, 0);
			table.SetColumnSpan(labelIntro, 2);
			table.Add("&Name:", this.textBoxName, 300);
			table.Add("&Email:", this.textBoxEmail, 300);
			table.Add("&Role:", this.comboBoxRole, 160);
			table.AddLine(labelRoleHint);

			RcButton buttonInvite = Ui.Button("buttonInvite", "Invite", null, "primary", buttonInvite_Click);
			RcButton buttonCancel = Ui.Button("buttonCancel", "Cancel", null, "secondary");
			buttonCancel.DialogResult = DialogResult.Cancel;
			AcceptButton = buttonInvite;
			CancelButton = buttonCancel;

			Controls.Add(table);
			Controls.Add(Ui.ButtonBar("panelButtons", buttonInvite, buttonCancel));
		}

		/// <summary>Shows the dialog; returns true when a user was created.</summary>
		public static new bool Show()
		{
			using Form dialog = Preview();
			return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK;
		}

		internal static Form Preview()
		{
			InviteUserDialog dialog = new();
			dialog.comboBoxRole.SelectedIndex = (int)UserRole.Sales;
			return dialog;
		}

		private UserRole SelectedRole => (UserRole)Math.Max(0, this.comboBoxRole.SelectedIndex);

		private bool ValidateInput()
		{
			Control first = null;
			if (this.textBoxName.Text.Trim().Length == 0)
			{
				this.errorProvider.SetError(this.textBoxName, "Enter a name.");
				first = this.textBoxName;
			}

			string emailError = null;
			if (!Notify.Try(() => emailError = SettingsService.ValidateEmail(this.textBoxEmail.Text), "Checking the email"))
				return false;
			if (emailError != null)
			{
				this.errorProvider.SetError(this.textBoxEmail, emailError);
				first ??= this.textBoxEmail;
			}

			first?.Focus();
			return first == null;
		}

		private void buttonInvite_Click(object sender, EventArgs e)
		{
			if (!ValidateInput())
				return;

			string name = this.textBoxName.Text.Trim();
			if (Notify.Try(() => SettingsService.InviteUser(name, this.textBoxEmail.Text.Trim(), SelectedRole), "Inviting the user"))
			{
				Notify.Success(name + " was invited as " + SelectedRole + ".");
				DialogResult = DialogResult.OK;
			}
		}

		private void textBox_TextChanged(object sender, EventArgs e) => this.errorProvider.SetError((Control)sender, "");

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.errorProvider.Dispose();
			base.Dispose(disposing);
		}
	}

	/// <summary>
	///  The advanced filter of the lists: conditions of the form "field operator value", combined with "all" or "any",
	///  edited in place with the QueryBuilder (as in the Wisej app). Applied by <see cref="QueryFilter"/>.
	/// </summary>
	public class FilterDialog : Form
	{
		private readonly QueryBuilder queryBuilder;

		public FilterDialog()
		{
			Ui.Dialog(this, "Advanced filter", new Size(680, 420));
			Name = "FilterDialog";
			Padding = new Padding(16, 12, 16, 0);

			Label labelHint = Ui.Label("labelHint", "Show the rows that match all or any of these conditions.", "muted", DockStyle.Top);
			labelHint.Height = 32;
			this.queryBuilder = new QueryBuilder { Name = "queryBuilder", Dock = DockStyle.Fill, MaxDepth = 0, ShowPreview = true, Font = Rc.Body };

			RcButton buttonOk = Ui.Button("buttonOk", "Apply", null, "primary");
			buttonOk.DialogResult = DialogResult.OK;
			RcButton buttonCancel = Ui.Button("buttonCancel", "Cancel", null, "secondary");
			buttonCancel.DialogResult = DialogResult.Cancel;
			RcButton buttonClear = Ui.Button("buttonClear", "Clear all", null, "secondary", (s, e) => this.queryBuilder.Root.Rules.Clear());
			AcceptButton = buttonOk;
			CancelButton = buttonCancel;
			FlowLayoutPanel bar = Ui.ButtonBar("panelButtons", buttonOk, buttonCancel);
			bar.Padding = new Padding(0, 12, 0, 12);
			buttonClear.Dock = DockStyle.Left;
			Panel bottom = new() { Name = "panelBottom", Dock = DockStyle.Bottom, Height = 60, BackColor = Color.Transparent };
			bar.Dock = DockStyle.Fill;
			Panel clearHost = new() { Dock = DockStyle.Left, Width = buttonClear.Width, Padding = new Padding(0, 12, 0, 12), BackColor = Color.Transparent };
			clearHost.Controls.Add(buttonClear);
			bottom.Controls.Add(bar);
			bottom.Controls.Add(clearHost);

			Controls.Add(this.queryBuilder);
			Controls.Add(labelHint);
			Controls.Add(bottom);
		}

		/// <summary>Edits the advanced filter; returns the new filter, or null when the user cancelled.</summary>
		public static FilterQuery Edit(IEnumerable<Services.FilterField> fields, FilterQuery current)
		{
			List<Services.FilterField> list = fields.ToList();
			using FilterDialog dialog = Preview(list, current);
			if (dialog.ShowDialog(Form.ActiveForm) != DialogResult.OK)
				return null;

			QueryGroup root = dialog.queryBuilder.Root;
			FilterQuery query = new() { MatchAll = root.Logic == QueryLogic.And };
			foreach (QueryRule rule in root.Rules)
			{
				Services.FilterField field = list.FirstOrDefault(f => f.Name == rule.Field);
				if (field != null)
					query.Rules.Add(new FilterRule { Field = field, Operator = FromBuilder(rule.Operator), Value = rule.Value });
			}

			return query;
		}

		/// <summary>The dialog with the fields and the filter in use, not shown.</summary>
		internal static FilterDialog Preview(List<Services.FilterField> list, FilterQuery current)
		{
			FilterDialog dialog = new();
			foreach (Services.FilterField field in list)
				dialog.queryBuilder.Fields.Add(new System.Windows.Forms.FilterField(field.Name, field.Caption, ToBuilder(field.Type), field.Choices));

			QueryGroup root = dialog.queryBuilder.Root;
			if (current != null)
			{
				root.Logic = current.MatchAll ? QueryLogic.And : QueryLogic.Or;
				foreach (FilterRule rule in current.Rules)
					root.Rules.Add(new QueryRule(rule.Field.Name, ToBuilder(rule.Operator), rule.Value));
			}

			return dialog;
		}

		private static System.Windows.Forms.FilterFieldType ToBuilder(Services.FilterFieldType type) => type switch
		{
			Services.FilterFieldType.Number => System.Windows.Forms.FilterFieldType.Number,
			Services.FilterFieldType.Date => System.Windows.Forms.FilterFieldType.Date,
			Services.FilterFieldType.Choice => System.Windows.Forms.FilterFieldType.Choice,
			_ => System.Windows.Forms.FilterFieldType.Text
		};

		private static QueryOperator ToBuilder(FilterOperator op) => op switch
		{
			FilterOperator.IsEmpty => QueryOperator.IsNull,
			FilterOperator.IsNotEmpty => QueryOperator.IsNotNull,
			_ => Enum.Parse<QueryOperator>(op.ToString())
		};

		private static FilterOperator FromBuilder(QueryOperator op) => op switch
		{
			QueryOperator.IsNull => FilterOperator.IsEmpty,
			QueryOperator.IsNotNull => FilterOperator.IsNotEmpty,
			_ => Enum.Parse<FilterOperator>(op.ToString())
		};
	}

	/// <summary>
	///  Development sign-in: picks one of the seeded users, without a password. There is no real authentication provider.
	/// </summary>
	public class SignInDialog : Form
	{
		private readonly ListView listViewUsers;
		private readonly ImageList imageListAvatars;
		private readonly RcButton buttonSignIn;

		public SignInDialog()
		{
			Ui.Dialog(this, "Sign in - Relay CRM", new Size(560, 440));
			Name = "SignInDialog";
			StartPosition = FormStartPosition.CenterScreen;
			ShowInTaskbar = true;

			Label labelLogo = Ui.Label("labelLogo", "Relay CRM", "text");
			labelLogo.Font = Rc.Font(22, 700);
			labelLogo.Location = new Point(20, 18);
			Label labelWelcome = Ui.Label("labelWelcome", "Welcome back. Choose who you are to continue.", "muted");
			labelWelcome.Location = new Point(22, 58);
			Label labelSignInAs = Ui.Label("labelSignInAs", "&Sign in as:", "strong");
			labelSignInAs.UseMnemonic = true;
			labelSignInAs.Location = new Point(22, 90);

			this.imageListAvatars = new ImageList { ImageSize = new Size(28, 28), ColorDepth = ColorDepth.Depth32Bit };
			this.listViewUsers = new ListView
			{
				Name = "listViewUsers",
				View = View.Details,
				MultiSelect = false,
				FullRowSelect = true,
				HeaderStyle = ColumnHeaderStyle.Nonclickable,
				SmallImageList = this.imageListAvatars,
				Bounds = new Rectangle(20, 114, 520, 230),
				Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
				Font = Rc.Body,
				BorderStyle = BorderStyle.FixedSingle,
			};
			this.listViewUsers.Columns.Add("Name", 190);
			this.listViewUsers.Columns.Add("Role", 90);
			this.listViewUsers.Columns.Add("Email", 220);
			this.listViewUsers.ItemActivate += (s, e) => SignInSelected();
			this.listViewUsers.SelectedIndexChanged += (s, e) => UpdateButton();

			Label labelNote = Ui.Label("labelNote", "No password needed: this sign-in is for development only.", "caption");
			labelNote.Location = new Point(22, 352);

			this.buttonSignIn = Ui.Button("buttonSignIn", "Sign in", null, "primary", (s, e) => SignInSelected());
			RcButton buttonExit = Ui.Button("buttonExit", "Exit", null, "secondary");
			buttonExit.DialogResult = DialogResult.Cancel;
			AcceptButton = this.buttonSignIn;
			CancelButton = buttonExit;

			Controls.AddRange(new Control[] { labelLogo, labelWelcome, labelSignInAs, this.listViewUsers, labelNote });
			Controls.Add(Ui.ButtonBar("panelButtons", this.buttonSignIn, buttonExit));
			Shown += (s, e) => this.listViewUsers.Focus();
		}

		/// <summary>Signs a user in; returns false when the user closed the dialog (the application then exits).</summary>
		public static bool SignIn()
		{
			List<UserItem> users = null;
			if (!Notify.Try(() => users = LookupService.Users(activeOnly: true), "Loading the users"))
				return false;
			if (users.Count == 0)
			{
				Notify.Error("There are no active users to sign in with.");
				return false;
			}

			using SignInDialog dialog = new();
			dialog.LoadUsers(users);
			return dialog.ShowDialog() == DialogResult.OK && CurrentUser.IsSignedIn;
		}

		internal static Form Preview()
		{
			SignInDialog dialog = new();
			dialog.LoadUsers(LookupService.Users(activeOnly: true));
			return dialog;
		}

		private void LoadUsers(List<UserItem> users)
		{
			// Admins first, then Managers, then Sales.
			this.listViewUsers.BeginUpdate();
			foreach (UserItem user in users.OrderBy(u => u.Role).ThenBy(u => u.Name))
			{
				this.imageListAvatars.Images.Add(user.Id.ToString(Fmt.Culture), Avatars.Bitmap(user.Name, user.AvatarColor, 28));
				ListViewItem item = new(user.Name, user.Id.ToString(Fmt.Culture)) { Tag = user.Id };
				item.SubItems.Add(user.Role.ToString());
				item.SubItems.Add(user.Email);
				this.listViewUsers.Items.Add(item);
			}

			this.listViewUsers.EndUpdate();
			this.listViewUsers.Items[0].Selected = true;
			this.listViewUsers.Items[0].Focused = true;
			UpdateButton();
		}

		private void UpdateButton() => this.buttonSignIn.Enabled = this.listViewUsers.SelectedItems.Count > 0;

		private void SignInSelected()
		{
			if (this.listViewUsers.SelectedItems.Count == 0)
				return;

			int userId = (int)this.listViewUsers.SelectedItems[0].Tag;
			if (Notify.Try(() => CurrentUser.SignIn(userId), "Signing in"))
			{
				DialogResult = DialogResult.OK;
				Close();
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.imageListAvatars.Dispose();
			base.Dispose(disposing);
		}
	}
}
