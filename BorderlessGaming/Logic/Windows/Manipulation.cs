using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using BorderlessGaming.Logic.Models;
using BorderlessGaming.Logic.Steam;
using BorderlessGaming.Logic.Misc.Utilities;
using BorderlessGaming.Properties;

namespace BorderlessGaming.Logic.Windows
{
    public static class Manipulation
    {
        // Cursor swap data
        private static Cursor curInvisibleCursor;

        private static IntPtr hCursorOriginal = IntPtr.Zero;

        // List of original screens prior to Windows taskbar hidden
        private static readonly List<OriginalScreenInfo> OriginalScreens = new List<OriginalScreenInfo>();

        // Windows taskbar hidden data
        public static bool WindowsTaskbarIsHidden;

        // Mouse cursor hidden data
        public static bool MouseCursorIsHidden;

        /// <summary>
        ///     remove the menu, resize the window, remove border, and maximize
        /// </summary>
        public static async Task MakeWindowBorderless(ProcessDetails processDetails, Form frmMain, IntPtr targetWindow,
            Rectangle targetFrame, Favorite favDetails)
        {
            if (NeedsDelay(targetWindow))
            {
                await MakeWindowBorderlessDelayed(processDetails, frmMain, targetWindow, targetFrame, favDetails);
            }
            else
            {
                // Automatically match a window to favorite details, if that information is available.
                // Note: if one is not available, the default settings will be used as a new Favorite() object.

                // Automatically match this window to a process

                // Failsafe to prevent rapid switching, but also allow a few changes to the window handle (to be persistent)
                if (processDetails != null)
                {
                    if (processDetails.MadeBorderless)
                    {
                        if (processDetails.MadeBorderlessAttempts > 3 || ! await processDetails.WindowHasTargetableStyles())
                        {
                            return;
                        }
                    }
                }

                if (favDetails.StretchRes)
                {
                    Core.ProcessWatcher.LeStretch();   
                }
            }

            // Make a note that we attempted to make the window borderless
            if (processDetails != null)
            {
                processDetails.MadeBorderless = true;
                processDetails.MadeBorderlessAttempts++;
            }
            if (SteamApi.IsLoaded)
            {
                if (SteamApi.UnlockAchievement("FIRST_TIME_BORDERLESS"))
                {
                    Console.WriteLine("Great!");
                }
            }
        }

        private static async Task MakeWindowBorderlessDelayed(ProcessDetails processDetails, Form frmMain,
            IntPtr targetWindow, Rectangle targetFrame, Favorite favDetails)
        {
            // Automatically match a window to favorite details, if that information is available.
            // Note: if one is not available, the default settings will be used as a new Favorite() object.

            // Automatically match this window to a process

            // Failsafe to prevent rapid switching, but also allow a few changes to the window handle (to be persistent)
            if (processDetails != null)
            {
                if (processDetails.MadeBorderless)
                {
                    if (processDetails.MadeBorderlessAttempts > 3 || ! await processDetails.WindowHasTargetableStyles())
                    {
                        return;
                    }
                }
            }

            if (favDetails.StretchRes)
            {
                Core.ProcessWatcher.LeStretch();   
            }
        }


        /// <summary>
        ///     Check if a window class contains Unreal because it differs per game.
        /// </summary>
        /// <param name="handle"></param>
        /// <returns></returns>
        private static bool IsUnreal(IntPtr handle)
        {
            return Native.GetWindowClassName(handle).ToLower().Contains("unreal");
        }

        private static bool NeedsDelay(IntPtr handle)
        {
            //other game engines
            var classNames = new List<string> {"YYGameMakerYY"};
            var className = Native.GetWindowClassName(handle);
            return IsUnreal(handle) || classNames.Any(name => name.Equals(className));
        }

        public static void RestoreWindow(ProcessDetails pd)
        {
            if (pd == null || !pd.MadeBorderless || pd.OriginalStyleFlagsStandard == 0)
            {
                return;
            }

            Native.SetWindowLong(pd.WindowHandle, WindowLongIndex.Style, pd.OriginalStyleFlagsStandard);
            Native.SetWindowLong(pd.WindowHandle, WindowLongIndex.ExtendedStyle, pd.OriginalStyleFlagsExtended);
            Native.SetWindowPos(pd.WindowHandle, IntPtr.Zero, pd.OriginalLocation.X, pd.OriginalLocation.Y,
                pd.OriginalLocation.Width, pd.OriginalLocation.Height,
                SetWindowPosFlags.ShowWindow | SetWindowPosFlags.NoZOrder);
            Native.SetWindowPos(pd.WindowHandle, Native.HWND_NOTTOPMOST, 0, 0, 0, 0,
                SetWindowPosFlags.NoActivate | SetWindowPosFlags.NoMove | SetWindowPosFlags.NoSize);
            pd.MadeBorderless = false;
            pd.MadeBorderlessAttempts = 0;
        }

        public static void ToggleWindowsTaskbarVisibility(Boolstate forced = Boolstate.Indeterminate)
        {
            try
            {
                var hTaskBar = Native.FindWindow("Shell_TrayWnd", null);

                if (hTaskBar.ToInt32() == Native.INVALID_HANDLE_VALUE || hTaskBar == IntPtr.Zero)
                {
                    return;
                }

                var TaskBarIsCurrentlyVisible = Native.IsWindowVisible(hTaskBar);
                var wantToMakeWindowsTaskbarVisible = forced == Boolstate.True
                    ? true
                    : forced ==Boolstate.False
                        ? false
                        : !TaskBarIsCurrentlyVisible;

                // For forced modes, if the taskbar is already visible and we're requesting to show it, then do nothing
                if (wantToMakeWindowsTaskbarVisible && TaskBarIsCurrentlyVisible)
                {
                    return;
                }

                // For forced modes, if the taskbar is already hidden and we're requesting to hide it, then do nothing
                if (!wantToMakeWindowsTaskbarVisible && !TaskBarIsCurrentlyVisible)
                {
                    return;
                }

                // If we're hiding the taskbar, let's take some notes on the original screen desktop work areas
                if (!wantToMakeWindowsTaskbarVisible)
                {
                    foreach (var screen in Screen.AllScreens)
                    {
                        var osi = new OriginalScreenInfo();
                        osi.Screen = screen;
                        osi.Workarea = new Native.Rect();
                        osi.Workarea.Left = screen.WorkingArea.Left;
                        osi.Workarea.Top = screen.WorkingArea.Top;
                        osi.Workarea.Right = screen.WorkingArea.Right;
                        osi.Workarea.Bottom = screen.WorkingArea.Bottom;
                        OriginalScreens.Add(osi);
                    }
                }

                // Show or hide the Windows taskbar
                Native.ShowWindow(hTaskBar,
                    wantToMakeWindowsTaskbarVisible ? WindowShowStyle.ShowNoActivate : WindowShowStyle.Hide);

                // Keep track of the taskbar state so we don't let the user accidentally close Borderless Gaming
                WindowsTaskbarIsHidden = !wantToMakeWindowsTaskbarVisible;

                if (wantToMakeWindowsTaskbarVisible)
                {
                    // If we're showing the taskbar, let's restore the original screen desktop work areas...
                    foreach (var osi in OriginalScreens)
                    {
                        Native.SystemParametersInfo(SPI.SPI_SETWORKAREA, 0, ref osi.Workarea, SPIF.SPIF_SENDCHANGE);
                    }

                    // ...and then forget them (we don't need them anymore)
                    OriginalScreens.Clear();

                    // And we need to redraw the system tray in case tray icons from other applications did something while the
                    // taskbar was hidden.  Simulating mouse movement over the system tray seems to be the best way to get this
                    // done.
                    RedrawWindowsSystemTrayArea();
                }
                else
                {
                    // If we're hiding the taskbar, let's set the screen desktop work area over the entire screen so that 
                    // maximizing windows works as expected.
                    foreach (var osi in OriginalScreens)
                    {
                        var rect = new Native.Rect();
                        rect.Left = osi.Screen.Bounds.Left;
                        rect.Top = osi.Screen.Bounds.Top;
                        rect.Right = osi.Screen.Bounds.Right;
                        rect.Bottom = osi.Screen.Bounds.Bottom;
                        Native.SystemParametersInfo(SPI.SPI_SETWORKAREA, 0, ref rect, SPIF.SPIF_SENDCHANGE);

                        // Note: WinAPI SystemParametersInfo() will automatically determine which screen by the rectangle we pass in.
                        //       (it's not possible to specify which screen we're referring to directly)
                    }
                }
            }
            catch
            {
            }
        }

        public static void ToggleMouseCursorVisibility(Form frmMain,
            Boolstate forced = Boolstate.Indeterminate)
        {
            if (forced == Boolstate.True && !MouseCursorIsHidden ||
                forced == Boolstate.False && MouseCursorIsHidden)
            {
                return;
            }

            if (forced == Boolstate.True || MouseCursorIsHidden)
            {
                Native.SetSystemCursor(hCursorOriginal, OCR_SYSTEM_CURSORS.OCR_NORMAL);
                Native.DestroyIcon(hCursorOriginal);
                hCursorOriginal = IntPtr.Zero;

                MouseCursorIsHidden = false;
            }
            else
            {
                string fileName = null;

                try
                {
                    hCursorOriginal = frmMain.Cursor.CopyHandle();

                    if (curInvisibleCursor == null)
                    {
                        // Can't load from a memory stream because the constructor new Cursor() does not accept animated or non-monochrome cursors
                        fileName = Path.GetTempPath() + Guid.NewGuid() + ".cur";

                        using (var fileStream = File.Open(fileName, FileMode.Create))
                        {
                            using (var ms = new MemoryStream(Resources.blank))
                            {
                                ms.WriteTo(fileStream);
                            }

                            fileStream.Flush();
                            fileStream.Close();
                        }

                        curInvisibleCursor = new Cursor(Native.LoadCursorFromFile(fileName));
                    }

                    Native.SetSystemCursor(curInvisibleCursor.CopyHandle(), OCR_SYSTEM_CURSORS.OCR_NORMAL);

                    MouseCursorIsHidden = true;
                }
                catch
                {
                    // swallow exception and assume cursor set failed
                }
                finally
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(fileName))
                        {
                            if (File.Exists(fileName))
                            {
                                File.Delete(fileName);
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static void RedrawWindowsSystemTrayArea()
        {
            try
            {
                // Windows XP and earlier
                var hNotificationArea = Native.FindWindowEx
                (
                    Native.FW(Native.FW(Native.FW(IntPtr.Zero, "Shell_TrayWnd"), "TrayNotifyWnd"), "SysPager"),
                    IntPtr.Zero,
                    "ToolbarWindow32",
                    "User Promoted Notification Area"
                );

                if (hNotificationArea == IntPtr.Zero || hNotificationArea.ToInt32() == Native.INVALID_HANDLE_VALUE)
                {
                    return;
                }

                // Get the notification bounds
                var rect = new Native.Rect();
                Native.GetClientRect(hNotificationArea, ref rect);

                // Wiggle the mouse over the notification area
                // Note: this doesn't actually move the mouse cursor on the screen -- this just sends a message to the system tray window
                //       that mouse movement occurred over it, forcing it to refresh.  Sending messages asking for a repaint or invalidated
                //       area don't work, but this does.
                for (uint x = 0; x < rect.Right; x += 5)
                for (uint y = 0; y < rect.Bottom; y += 5)
                {
                    Native.SendMessage(hNotificationArea, Native.WM_MOUSEMOVE, 0, (y << 16) | x);
                }
            }
            catch
            {
                // ignored
            }
        }

        private class OriginalScreenInfo
        {
            public Screen Screen;
            public Native.Rect Workarea; // with Windows taskbar
        }
    }
}