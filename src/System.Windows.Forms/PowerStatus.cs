// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>Indicates current system power status information. Not available: reports a desktop on AC power.</summary>
public class PowerStatus
{
    internal PowerStatus()
    {
    }

    public PowerLineStatus PowerLineStatus => PowerLineStatus.Online;

    public BatteryChargeStatus BatteryChargeStatus => BatteryChargeStatus.NoSystemBattery;

    public int BatteryFullLifetime => -1;

    public float BatteryLifePercent => 1f;

    public int BatteryLifeRemaining => -1;
}
