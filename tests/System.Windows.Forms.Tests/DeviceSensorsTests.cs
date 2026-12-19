// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Numerics;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The motion and environment sensors, the flashlight, geocoding and the shortcuts of the home screen with the fakes of
///  <see cref="HeadlessDevice"/>: readings on the UI thread (the latest one when they come faster), shakes, the compass
///  filter, start and stop; the desktop without a platform device.
/// </summary>
public class DeviceSensorsTests : HeadlessTest, IDisposable
{
    private readonly HeadlessDevice _device = new();

    public DeviceSensorsTests()
    {
        Device.ResetForTests();
        Platform.Device = _device;
    }

    public new void Dispose()
    {
        Device.ResetForTests();
        Platform.Device = null;
        base.Dispose();
    }

    private static T Run<T>(Task<T> task)
    {
        long end = Environment.TickCount64 + 5000;
        while (!task.IsCompleted && Environment.TickCount64 < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }

        Assert.True(task.IsCompleted, "The task did not complete.");
        return task.GetAwaiter().GetResult();
    }

    private static void Pump()
    {
        for (int i = 0; i < 3; i++)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(5));
        }
    }

    [Fact]
    public void WithoutPlatformDevice_SensorsFlashlightGeocodingAndShortcutsAreUnsupported()
    {
        Platform.Device = null;
        Assert.False(Device.Accelerometer.IsSupported || Device.Gyroscope.IsSupported || Device.Magnetometer.IsSupported);
        Assert.False(Device.Compass.IsSupported || Device.Barometer.IsSupported || Device.OrientationSensor.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => Device.Accelerometer.Start());
        Assert.False(Device.Accelerometer.IsMonitoring);
        Device.Accelerometer.Stop();

        Assert.False(Device.Flashlight.IsSupported || Device.Flashlight.IsOn);
        Assert.Throws<PlatformNotSupportedException>(() => Device.Flashlight.TurnOn());

        Assert.False(Device.Geocoding.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Geocoding.GetLocationsAsync("Rome"); });

        Assert.False(Device.AppShortcuts.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => Device.AppShortcuts.Get());

        // The application's own geocoding service works everywhere.
        HeadlessGeocoding service = new();
        service.Places.Add(new Placemark { Location = new Location(1, 2), Locality = "Web" });
        Device.Geocoding.Provider = service;
        Assert.True(Device.Geocoding.IsSupported);
        Assert.Equal("Web", Assert.Single(Run(Device.Geocoding.GetPlacemarksAsync(1, 2))).Locality);
    }

    [Fact]
    public void Accelerometer_RaisesReadingsOnTheUIThread()
    {
        List<AccelerometerReading> readings = [];
        Thread? raisedOn = null;
        Device.Accelerometer.ReadingChanged += (s, e) =>
        {
            readings.Add(e.Reading);
            raisedOn = Thread.CurrentThread;
        };

        Device.Accelerometer.Start(SensorSpeed.Game);
        Assert.True(Device.Accelerometer.IsMonitoring);
        Assert.Equal(SensorSpeed.Game, _device.Sensors.Started[SensorType.Accelerometer]);

        Task.Run(() => _device.Sensors.Report(SensorType.Accelerometer, new Vector4(0, 0, 1, 0))).Wait();
        Assert.Empty(readings);
        Pump();
        Assert.Equal(new Vector3(0, 0, 1), Assert.Single(readings).Acceleration);
        Assert.Equal(Thread.CurrentThread, raisedOn);
        Assert.Equal(readings[0], Device.Accelerometer.LastReading);

        Device.Accelerometer.Stop();
        Assert.False(Device.Accelerometer.IsMonitoring);
        Assert.False(_device.Sensors.Report(SensorType.Accelerometer, new Vector4(1, 0, 0, 0)));
        Pump();
        Assert.Single(readings);
    }

    [Fact]
    public void Readings_FasterThanTheUIThread_RaiseTheLatest()
    {
        List<double> pressures = [];
        Device.Barometer.ReadingChanged += (s, e) => pressures.Add(e.Reading.PressureInHectopascals);
        Device.Barometer.Start(SensorSpeed.Fastest);
        for (int i = 1; i <= 5; i++)
        {
            _device.Sensors.Report(SensorType.Barometer, new Vector4(1000 + i, 0, 0, 0));
        }

        Pump();
        Assert.Equal([1005.0], pressures);
        _device.Sensors.Report(SensorType.Barometer, new Vector4(990, 0, 0, 0));
        Pump();
        Assert.Equal([1005.0, 990.0], pressures);
    }

    [Fact]
    public void Stop_DropsTheReadingsAlreadyQueued()
    {
        int raised = 0;
        Device.Gyroscope.ReadingChanged += (s, e) => raised++;
        Device.Gyroscope.Start();
        _device.Sensors.Report(SensorType.Gyroscope, new Vector4(1, 2, 3, 0));
        Device.Gyroscope.Stop();
        Pump();
        Assert.Equal(0, raised);

        Device.Gyroscope.Start();
        _device.Sensors.Report(SensorType.Gyroscope, new Vector4(1, 2, 3, 0));
        Pump();
        Assert.Equal(1, raised);
        Assert.Equal(new Vector3(1, 2, 3), Device.Gyroscope.LastReading!.Value.AngularVelocity);
    }

    [Fact]
    public void Sensors_ConvertTheirReadings()
    {
        Device.Magnetometer.Start();
        Device.OrientationSensor.Start();
        Device.Compass.Start();
        _device.Sensors.Report(SensorType.Magnetometer, new Vector4(10, 20, 30, 0));
        _device.Sensors.Report(SensorType.OrientationSensor, new Vector4(0, 0, 0, 1));
        _device.Sensors.Report(SensorType.Compass, new Vector4(90, 0, 0, 0));
        Pump();
        Assert.Equal(new Vector3(10, 20, 30), Device.Magnetometer.LastReading!.Value.MagneticField);
        Assert.Equal(Quaternion.Identity, Device.OrientationSensor.LastReading!.Value.Orientation);
        Assert.Equal(90.0, Device.Compass.LastReading!.Value.HeadingMagneticNorth);
    }

    [Fact]
    public void Compass_LowPassFilter_AveragesTheDirections()
    {
        Device.Compass.Start(SensorSpeed.UI, applyLowPassFilter: true);

        // 350° and 10°: the mean direction is north, not 180°.
        _device.Sensors.Report(SensorType.Compass, new Vector4(350, 0, 0, 0));
        _device.Sensors.Report(SensorType.Compass, new Vector4(10, 0, 0, 0));
        Pump();
        double heading = Device.Compass.LastReading!.Value.HeadingMagneticNorth;
        Assert.True(heading < 0.001 || heading > 359.999, $"north, not {heading}");
    }

    [Fact]
    public void Accelerometer_ShakeDetected()
    {
        int shakes = 0;
        Device.Accelerometer.ShakeDetected += (s, e) => shakes++;
        Device.Accelerometer.Start(SensorSpeed.Game);
        DateTimeOffset start = DateTimeOffset.UtcNow;
        for (int i = 0; i < 20; i++)
        {
            _device.Sensors.Report(SensorType.Accelerometer, new Vector4(0, 0, 1, 0), start.AddMilliseconds(i * 20));
        }

        Pump();
        Assert.Equal(0, shakes);

        // More than 2 g for 600 ms: one shake (the detector starts again after it).
        for (int i = 0; i < 30; i++)
        {
            _device.Sensors.Report(SensorType.Accelerometer, new Vector4(i % 2 == 0 ? 2 : -2, 0, 1, 0), start.AddMilliseconds(400 + i * 20));
        }

        Pump();
        Assert.Equal(1, shakes);
    }

    [Fact]
    public void UnsupportedSensor_ThrowsOnStart()
    {
        _device.Sensors.Supported.Remove(SensorType.Barometer);
        Assert.False(Device.Barometer.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => Device.Barometer.Start());
        Assert.True(Device.Accelerometer.IsSupported);
    }

    [Fact]
    public void Flashlight_TurnsOnAndOff()
    {
        Assert.True(Device.Flashlight.IsSupported);
        Assert.False(Device.Flashlight.IsOn);
        Assert.True(Device.Flashlight.TurnOn());
        Assert.True(Device.Flashlight.IsOn && _device.Flashlight.IsOn);
        Assert.True(Run(Device.Flashlight.TurnOffAsync()));
        Assert.False(Device.Flashlight.IsOn);
        Assert.Equal(2, _device.Flashlight.Switches);

        _device.Flashlight.IsSupported = false;
        Assert.False(Device.Flashlight.IsSupported || Device.Flashlight.TurnOn());
    }

    [Fact]
    public void Geocoding_FindsLocationsAndAddresses_OnTheUIThread()
    {
        _device.Geocoding.Places.Add(new Placemark { Location = new Location(41.9028, 12.4964), Locality = "Rome", CountryName = "Italy", CountryCode = "IT" });
        _device.Geocoding.Places.Add(new Placemark { Location = new Location(45.4642, 9.19), Locality = "Milan", CountryName = "Italy", CountryCode = "IT" });
        Assert.True(Device.Geocoding.IsSupported);

        Task<IReadOnlyList<Location>> task = Device.Geocoding.GetLocationsAsync("rome");
        Thread? completedOn = null;
        task.ContinueWith(_ => completedOn = Thread.CurrentThread, TaskContinuationOptions.ExecuteSynchronously);
        Assert.Equal(41.9028, Assert.Single(Run(task)).Latitude);
        Assert.Equal(Thread.CurrentThread, completedOn);

        Assert.Equal("Milan", Assert.Single(Run(Device.Geocoding.GetPlacemarksAsync(new Location(45.4642, 9.19)))).Locality);
        Assert.Empty(Run(Device.Geocoding.GetPlacemarksAsync(0, 0)));
        Assert.Empty(Run(Device.Geocoding.GetLocationsAsync("Atlantis")));
    }

    [Fact]
    public void Geocoding_Provider_ReplacesThePlatforms()
    {
        HeadlessGeocoding service = new();
        service.Places.Add(new Placemark { Location = new Location(1, 2), Locality = "Service" });
        Device.Geocoding.Provider = service;
        Assert.Equal("Service", Assert.Single(Run(Device.Geocoding.GetPlacemarksAsync(1, 2))).Locality);

        Device.Geocoding.Provider = null;
        Assert.Same(_device.Geocoding, Device.Geocoding.Provider);
        Assert.Empty(Run(Device.Geocoding.GetPlacemarksAsync(1, 2)));
    }

    [Fact]
    public void AppShortcuts_SetGetAndActivate()
    {
        Assert.True(Device.AppShortcuts.IsSupported);
        Assert.True(Device.AppShortcuts.Set(new AppShortcut("new", "New order", icon: "add"), new AppShortcut("search", "Search", "Find a customer")));
        Assert.Equal(["new: New order", "search: Search"], Device.AppShortcuts.Get().Select(s => s.ToString()));
        Assert.Equal("Find a customer", Run(Device.AppShortcuts.GetAsync())[1].Subtitle);
        Assert.Throws<ArgumentException>(() => Device.AppShortcuts.Set(new AppShortcut("a", "A"), new AppShortcut("a", "B")));

        List<string> activated = [];
        Device.AppShortcuts.Activated += (s, e) => activated.Add($"{e.Id} {e.Launched}");
        _device.AppShortcuts.Activate("search");
        Pump();
        Assert.Equal(["search False"], activated);
        Assert.Null(Device.AppShortcuts.LaunchId);

        Assert.True(Device.AppShortcuts.Clear());
        Assert.Empty(Device.AppShortcuts.Get());
    }

    [Fact]
    public void AppShortcuts_TheLaunchShortcut_IsRaisedToTheFirstHandler()
    {
        _device.AppShortcuts.Activate("new", launched: true);
        Pump();
        Assert.Equal("new", Device.AppShortcuts.LaunchId);

        List<string> activated = [];
        Device.AppShortcuts.Activated += (s, e) => activated.Add(e.Id);
        Pump();
        Assert.Equal(["new"], activated);
    }
}
