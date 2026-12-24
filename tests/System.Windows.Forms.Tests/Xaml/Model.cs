// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests.Xaml;

public class Customer
{
    public string? Name { get; set; }

    public string? Country { get; set; }

    public decimal? Credit { get; set; }

    public List<Order> Orders { get; } = [];
}

public class Order
{
    public DateTime Date { get; set; }

    public decimal Total { get; set; }
}

/// <summary>Like the Resources class generated for a project: internal.</summary>
internal static class Images
{
    internal static Image Logo { get; } = new Bitmap(8, 6);
}
