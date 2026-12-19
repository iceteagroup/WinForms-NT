// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.Win32;
using System.Windows.Forms.Platform.X11;
using NorthwindDashboard.Controls;

namespace NorthwindDashboard
{
	/// <summary>
	///  <c>NorthwindDashboard --shots &lt;dir&gt; [--theme dark] [--size WxH]</c> (docs/NORTHWIND-SHOTS.md): shows the
	///  three states of the screenshot set (<see cref="ShotState.Names"/>) in the real window of the desktop backend and
	///  saves the client area of the page as the screen shows it: X11 reads it from the X server (XGetImage of the root
	///  window), Win32 from the screen (BitBlt), AppKit with <c>screencapture -R</c>. When the screen cannot be read (no
	///  desktop session) or the page is not whole on it (a display smaller than the page: on macOS the page keeps its
	///  size all the same, <c>WINFORMS_NT_UNCONSTRAINED=1</c>, set by Program), the pictures are composed from the
	///  windows' own drawing, the page and the dialog over it with its frame where the screen has them, and the log says
	///  so ("SHOTS: capture: ..." once, and the source of each picture). A page that did not get the size asked fails the
	///  run (exit code 2): the pictures of a set have one size.
	/// </summary>
	internal static class Shots
	{
		public static void Run(MainPage page, string directory, string theme, Size size)
		{
			directory = Path.GetFullPath(directory);
			Directory.CreateDirectory(directory);
			int exitCode = 2;
			System.Threading.Timer watchdog = new(_ =>
			{
				Console.Error.WriteLine("SHOTS: timeout");
				Environment.Exit(4);
			}, null, TimeSpan.FromSeconds(180), System.Threading.Timeout.InfiniteTimeSpan);

			page.Shown += async (s, e) =>
			{
				try
				{
					exitCode = await Take(page, directory, theme, size) ? 0 : 2;
				}
				catch (Exception ex)
				{
					Console.Error.WriteLine($"SHOTS: failed: {ex}");
					exitCode = 3;
				}

				page.Close();
			};
			// The pointer away from where the page will be, before it is shown: nothing under it is drawn hot and no
			// tooltip opens (the page is centered; the right edge of the screen is outside it).
			ParkPointer(Screen.PrimaryScreen.Bounds);
			Application.Run(page);
			watchdog.Dispose();
			Environment.ExitCode = exitCode;
		}

		private static async Task<bool> Take(MainPage page, string directory, string theme, Size size)
		{
			string platform = Application.Platform.Name switch
			{
				"X11" => "linux",
				"Win32" => "windows",
				"AppKit" => "macos",
				string name => name.ToLowerInvariant()
			};
			Rectangle screen = Screen.FromControl(page).Bounds;
			Console.WriteLine($"SHOTS: {platform} ({Application.Platform.Name}), theme {Application.ThemeName}, font {Nw.FontFamilyName}, client {page.ClientSize.Width}x{page.ClientSize.Height}, " +
				$"window {page.Bounds}, screen {screen}, scale {page.DeviceDpi / 96f:0.##}, profile {Responsive.ActiveProfile}");

			bool ok = true;
			if (page.ClientSize != size)
			{
				Console.WriteLine($"SHOTS: FAILED: the client area is {page.ClientSize.Width}x{page.ClientSize.Height}, not the {size.Width}x{size.Height} asked (the desktop limits the window); the pictures are taken all the same");
				ok = false;
			}

			Rectangle client = page.RectangleToScreen(page.ClientRectangle);
			Console.WriteLine(screen.Contains(client)
				? $"SHOTS: capture: the screen (the page {client} is whole on the screen {screen}); the windows' own drawing if it cannot be read"
				: $"SHOTS: capture: the windows' own drawing, composed as on the screen (the page {client} is not whole on the screen {screen})");

			page.Activate();
			ParkPointer(screen);
			await Delay(1500);

			foreach (string name in ShotState.Names)
			{
				Form dialog = ShotState.Named(name).Apply(page);
				await Delay(1500);
				string file = Path.Combine(directory, $"{platform}-{theme}-{name}.png");
				string source = Capture(page, dialog, file);
				bool written = File.Exists(file) && new FileInfo(file).Length > 0;
				Console.WriteLine(written ? $"SHOTS: {file} ({source})" : $"SHOTS: {file} was not written");
				ok &= written;
			}

			return ok;
		}

		// Moves the pointer of the system to the right edge of the screen (Cursor.Position cannot be set in WinForms-NT):
		// XWarpPointer, SetCursorPos, CGWarpMouseCursorPosition. On macOS to the right end of the menu bar: no window
		// is there, also when the page is larger than the display.
		private static void ParkPointer(Rectangle screen)
		{
			int x = screen.Right - 2, y = OperatingSystem.IsMacOS() ? screen.Top + 2 : screen.Top + screen.Height / 2;
			try
			{
				if (OperatingSystem.IsWindows())
				{
					SetCursorPos(x, y);
				}
				else if (OperatingSystem.IsMacOS())
				{
					CGWarpMouseCursorPosition(new CGPoint { X = x, Y = y });
				}
				else if (Application.Platform is X11Platform)
				{
					IntPtr display = XOpenDisplay(null);
					if (display != IntPtr.Zero)
					{
						// The native pixels of the default screen (the logical size differs when the desktop is scaled).
						int screenNumber = XDefaultScreen(display);
						XWarpPointer(display, IntPtr.Zero, XRootWindow(display, screenNumber), 0, 0, 0, 0, XDisplayWidth(display, screenNumber) - 2, XDisplayHeight(display, screenNumber) / 2);
						XCloseDisplay(display);
					}
				}
			}
			catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
			{
				Console.WriteLine($"SHOTS: the pointer could not be moved: {ex.Message}");
			}
		}

		[DllImport("user32.dll")]
		private static extern int SetCursorPos(int x, int y);

		[StructLayout(LayoutKind.Sequential)]
		private struct CGPoint
		{
			public double X;
			public double Y;
		}

		[DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
		private static extern int CGWarpMouseCursorPosition(CGPoint point);

		[DllImport("libX11.so.6")]
		private static extern IntPtr XOpenDisplay(string name);

		[DllImport("libX11.so.6")]
		private static extern int XCloseDisplay(IntPtr display);

		[DllImport("libX11.so.6")]
		private static extern int XDefaultScreen(IntPtr display);

		[DllImport("libX11.so.6")]
		private static extern IntPtr XRootWindow(IntPtr display, int screen);

		[DllImport("libX11.so.6")]
		private static extern int XDisplayWidth(IntPtr display, int screen);

		[DllImport("libX11.so.6")]
		private static extern int XDisplayHeight(IntPtr display, int screen);

		[DllImport("libX11.so.6")]
		private static extern int XWarpPointer(IntPtr display, IntPtr source, IntPtr destination, int sourceX, int sourceY, uint sourceWidth, uint sourceHeight, int x, int y);

		private static string Capture(MainPage page, Form dialog, string file)
		{
			Rectangle area = page.RectangleToScreen(page.ClientRectangle);
			Rectangle screen = Screen.FromControl(page).Bounds;
			bool whole = screen.Contains(area);
			Bitmap shot = null;
			string source = null;
			try
			{
				// A page that is not whole on the screen is not read from it (the part outside would be missing or black).
				switch (whole ? Application.Platform : null)
				{
					case X11Platform x11:
						shot = x11.CaptureScreen(area);
						source = "screen: X11 XGetImage of the root window";
						break;

					case Win32Platform win32:
						shot = win32.CaptureScreen(area);
						source = "screen: Win32 BitBlt";
						break;

					case { Name: "AppKit" }:
						if (ScreenCapture(area, file))
						{
							shot = LoadCopy(file);
							source = "screen: screencapture -R";
						}

						break;
				}
			}
			catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or ArgumentException)
			{
				Console.WriteLine($"SHOTS: the screen could not be read: {ex.Message}");
			}

			// A screen that shows something else (a locked or missing desktop session gives one color), or a page that
			// does not fit the screen: the windows' own drawing.
			if (shot is null || CountColors(shot) < 16)
			{
				if (whole)
					Console.WriteLine($"SHOTS: no usable picture of the screen ({(shot is null ? "none" : "blank")}); drawing the windows instead");

				shot?.Dispose();
				shot = new Bitmap(page.ClientSize.Width, page.ClientSize.Height, PixelFormat.Format32bppArgb);
				page.DrawClient(shot);
				if (dialog is not null)
				{
					using Bitmap top = new(dialog.Width, dialog.Height, PixelFormat.Format32bppArgb);
					dialog.DrawToBitmap(top, new Rectangle(0, 0, dialog.Width, dialog.Height));
					using Graphics g = Graphics.FromImage(shot);
					g.DrawImage(top, dialog.Left - area.X, dialog.Top - area.Y);
				}

				source = dialog is null
					? "the window's own drawing (DrawToBitmap), not the screen"
					: $"the windows' own drawing (DrawToBitmap), not the screen: the page, and the dialog with its frame at {dialog.Left - area.X},{dialog.Top - area.Y} of the page";
			}

			using (shot)
			{
				shot.Save(file, ImageFormat.Png);
				return $"{shot.Width}x{shot.Height}, {source}";
			}
		}

		// macOS: the screen region (points, origin at the top left of the main display), without the pointer.
		private static bool ScreenCapture(Rectangle area, string file)
		{
			File.Delete(file);
			using Process process = Process.Start(new ProcessStartInfo("screencapture", ["-x", "-R", $"{area.X},{area.Y},{area.Width},{area.Height}", file]) { UseShellExecute = false });
			return process is not null && process.WaitForExit(15000) && File.Exists(file);
		}

		private static Bitmap LoadCopy(string file)
		{
			using MemoryStream stream = new(File.ReadAllBytes(file));
			using Bitmap loaded = new(stream);
			return new Bitmap(loaded);
		}

		private static int CountColors(Bitmap bitmap)
		{
			HashSet<int> colors = [];
			for (int y = 0; y < bitmap.Height; y += Math.Max(1, bitmap.Height / 60))
			{
				for (int x = 0; x < bitmap.Width; x += Math.Max(1, bitmap.Width / 80))
					colors.Add(bitmap.GetPixel(x, y).ToArgb());
			}

			return colors.Count;
		}

		// Waits while the message loop runs (a WinForms timer).
		private static Task Delay(int milliseconds)
		{
			TaskCompletionSource completion = new();
			Timer timer = new() { Interval = milliseconds };
			timer.Tick += (s, e) =>
			{
				timer.Dispose();
				completion.TrySetResult();
			};
			timer.Start();
			return completion.Task;
		}
	}
}
