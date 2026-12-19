///////////////////////////////////////////////////////////////////////////////
//
// (C) 2026 ICE TEA GROUP LLC - ALL RIGHTS RESERVED
//
//
//
// ALL INFORMATION CONTAINED HEREIN IS, AND REMAINS
// THE PROPERTY OF ICE TEA GROUP LLC AND ITS SUPPLIERS, IF ANY.
// THE INTELLECTUAL PROPERTY AND TECHNICAL CONCEPTS CONTAINED
// HEREIN ARE PROPRIETARY TO ICE TEA GROUP LLC AND ITS SUPPLIERS
// AND MAY BE COVERED BY U.S. AND FOREIGN PATENTS, PATENT IN PROCESS, AND
// ARE PROTECTED BY TRADE SECRET OR COPYRIGHT LAW.
//
// DISSEMINATION OF THIS INFORMATION OR REPRODUCTION OF THIS MATERIAL
// IS STRICTLY FORBIDDEN UNLESS PRIOR WRITTEN PERMISSION IS OBTAINED
// FROM ICE TEA GROUP LLC.
//

///////////////////////////////////////////////////////////////////////////////

using System;
using System.Linq;
using NorthwindDashboard.Data;
using NorthwindDashboard.Views;
using System.Windows.Forms;
using NorthwindDashboard.Controls;

namespace NorthwindDashboard.Dialogs
{

	/// <summary>
	/// Order details: progress, customer, sales rep, lines and totals, with a shipping action for open orders.
	/// </summary>
	/// <example>
	/// <code>
	/// OrderDialog.ShowOrder(context, context.Database.FindOrder(10248));
	/// </code>
	/// </example>
	public partial class OrderDialog : Form
	{

		#region Constructors

		/// <summary>
		/// Creates an empty dialog for the designer.
		/// </summary>
		public OrderDialog()
		{
			InitializeComponent();

			StartPosition = FormStartPosition.CenterParent;
			// No size grip (a modal form shows one by default): the dialog looks the same shown modal or not.
			SizeGripStyle = SizeGripStyle.Hide;
			NwGrid.ApplyAll(this);

			// The Phone profile (responsive-profiles.json) stacks the parties and the totals; the dialog takes the whole screen.
			responsive = new ResponsiveLayout(this, nameof(OrderDialog), e => FitProfile());
		}

		/// <summary>
		/// Creates the dialog for an order.
		/// </summary>
		/// <param name="context">Session context.</param>
		/// <param name="order">Order to show.</param>
		public OrderDialog(DashboardContext context, Order order) : this()
		{
			this.context = context ?? throw new ArgumentNullException(nameof(context));
			this.order = order ?? throw new ArgumentNullException(nameof(order));

			titleLabel.Text = "Order " + order.Number;
			subtitleLabel.Text = "Placed " + DashboardStyle.Date(order.OrderDate) + " · " + order.Lines.Count + " lines · " +
				order.Units + " units · via " + order.Shipper.Company;

			customerAvatar.Text = order.Customer.Company;
			customerAvatar.Label = order.Customer.Company;
			customerAvatar.SubLabel = order.Customer.Contact + " · " + order.Customer.ContactTitle;
			shipToLabel.Text = "Ship to " + order.ShipName + ", " + order.ShipAddress + Environment.NewLine +
				order.ShipPostalCode + " " + order.ShipCity + (string.IsNullOrEmpty(order.ShipRegion) ? "" : ", " + order.ShipRegion) + ", " + order.ShipCountry;

			salesRepAvatar.Text = order.Employee.FullName;
			salesRepAvatar.Label = order.Employee.FullName;
			salesRepAvatar.SubLabel = order.Employee.Title;

			linesGrid.DataSource = order.Lines.Select(l => new LineRow(l)).ToList();
			linesGrid.CurrentCell = null;
			totalsLabel.Text = "Subtotal " + DashboardStyle.MoneyCents(order.Subtotal) + "   ·   Freight " + DashboardStyle.MoneyCents(order.Freight) +
				"   ·   Total " + DashboardStyle.MoneyCents(order.Subtotal + order.Freight);

			UpdateStatus();
		}

		#endregion

		#region Methods

		/// <summary>
		/// Shows the details of an order as a modal dialog. Returns once the dialog is shown: the views do nothing
		/// after it (see <see cref="ShowOrderAsync"/>).
		/// </summary>
		/// <param name="context">Session context.</param>
		/// <param name="order">Order to show.</param>
		public static void ShowOrder(DashboardContext context, Order order)
		{
			_ = ShowOrderAsync(context, order);
		}

		/// <summary>
		/// Shows the details of an order as a modal dialog without blocking the caller: the task completes when the
		/// dialog is closed. ShowDialogAsync runs no nested message loop, so the same code works on the desktop, on
		/// phones and in every browser (also where the page cannot block: Application.CanBlock).
		/// </summary>
		/// <param name="context">Session context.</param>
		/// <param name="order">Order to show.</param>
		public static async System.Threading.Tasks.Task ShowOrderAsync(DashboardContext context, Order order)
		{
			if (context == null || order == null)
				return;

			using var dialog = new OrderDialog(context, order);
			Form owner = Form.ActiveForm;
			await (owner != null ? dialog.ShowDialogAsync(owner) : dialog.ShowDialogAsync());
		}

		#endregion

		#region Implementation

		private readonly ResponsiveLayout responsive;
		private System.Drawing.Rectangle? designBounds;

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			FitProfile();
		}

		// Full screen on a phone: the main page's client area (the whole screen on Android, where an owned window
		// always covers it; the browser in Wisej), else back to the designed size.
		private void FitProfile()
		{
			if (responsive is null || (!IsHandleCreated && !Visible))
				return;

			if (Responsive.ActiveProfile == Responsive.Phone)
			{
				designBounds ??= Bounds;
				Form owner = Owner ?? Application.OpenForms.OfType<MainPage>().FirstOrDefault();
				if (owner is null)
				{
					WindowState = FormWindowState.Maximized;
					return;
				}

				Padding = new Padding(16, 12, 16, 12);
				Bounds = owner.RectangleToScreen(owner.ClientRectangle);
			}
			else if (designBounds is System.Drawing.Rectangle bounds)
			{
				designBounds = null;
				Padding = new Padding(24, 16, 24, 16);
				Size = bounds.Size;
				if (Owner is not null)
					Location = new System.Drawing.Point(
						Owner.Left + (Owner.Width - Width) / 2,
						Owner.Top + (Owner.Height - Height) / 2);
			}
		}

		private readonly DashboardContext context;
		private readonly Order order;

		private void UpdateStatus()
		{
			var status = context.StatusOf(order);
			var stage = context.StageOf(order);
			var shipped = context.ShippedDate(order);

			statusChip.Text = DashboardStyle.StatusText(status);
			statusChip.Tone = DashboardStyle.StatusTone(status);

			stepper.Steps[0].State = StepState.Completed;
			stepper.Steps[0].Description = DashboardStyle.Date(order.OrderDate);

			stepper.Steps[1].State = shipped != null || stage == FulfillmentStage.Packed ? StepState.Completed : StepState.Active;
			stepper.Steps[1].Description = shipped != null ? "Done" : stage == FulfillmentStage.Packed ? "Packed" : stage == FulfillmentStage.Picking ? "Picking" : "Waiting";

			if (shipped is DateTime date)
			{
				int late = (date - order.RequiredDate).Days;
				stepper.Steps[2].State = late > 0 ? StepState.Error : StepState.Completed;
				stepper.Steps[2].Description = DashboardStyle.Date(date) + (late > 0 ? " · " + late + (late == 1 ? " day late" : " days late") : "");
				stepper.Steps[3].State = late > 0 ? StepState.Error : StepState.Completed;
			}
			else
			{
				stepper.Steps[2].State = stage == FulfillmentStage.Packed ? StepState.Active : StepState.Pending;
				stepper.Steps[2].Description = "Not shipped";
				stepper.Steps[3].State = status == OrderStatus.Overdue ? StepState.Error : StepState.Pending;
			}

			stepper.Steps[3].Description = DashboardStyle.Date(order.RequiredDate);
			shipButton.Visible = shipped == null;
		}

		private void shipButton_Click(object sender, EventArgs e)
		{
			context.SetStage(order, FulfillmentStage.Shipped);
			UpdateStatus();
			AlertBox.Show("Order " + order.Number + " shipped via " + order.Shipper.Company + ".", MessageBoxIcon.Information, allowHtml: false);
		}

		private void customerAvatar_Click(object sender, EventArgs e)
		{
			Close();
			context.Navigate(DashboardArea.Customers, order.Customer);
		}

		private void salesRepAvatar_Click(object sender, EventArgs e)
		{
			Close();
			context.Navigate(DashboardArea.Team, order.Employee);
		}

		private sealed class LineRow
		{
			public LineRow(OrderLine line)
			{
				Product = line.Product.Name;
				Category = line.Product.Category.Name + " · " + line.Product.QuantityPerUnit;
				Quantity = line.Quantity;
				UnitPrice = line.UnitPrice;
				Discount = line.Discount;
				Total = line.Total;
			}

			public string Product { get; }

			public string Category { get; }

			public int Quantity { get; }

			public decimal UnitPrice { get; }

			public decimal Discount { get; }

			public decimal Total { get; }
		}

		#endregion

	}
}
