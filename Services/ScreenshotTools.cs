/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

// В этом файле «Point» и «Rectangle» — из WinForms-мира (физические пиксели),
// логические координаты окна остаются Avalonia.Rect.
using Point = Avalonia.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = Avalonia.Platform.Screen;
using AImage = Avalonia.Controls.Image;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;
using AColor = Avalonia.Media.Color;
using ABrushes = Avalonia.Media.Brushes;

namespace SiaEdit.Services;

/// Снимки экрана из меню в трее: весь экран или выделенная область, в файл или в буфер.
public static class ScreenshotTools
{
    /// Куда сообщать о результате (трей SiaEdit показывает подсказку).
    public static Action<string>? Notice;

    /// Окно-хозяин: у него спрашиваем, куда сохранять снимок (ставится из App).
    public static Window? Owner;

    /// Пауза после щелчка в меню трея: меню должно успеть закрыться, иначе оно попадёт в снимок.
    private const int MenuSettleMs = 500;

    /// Пауза после того, как своё окно спрятали: чужая программа должна успеть перерисоваться.
    private const int OwnerHideMs = 220;

    // ---------------------------------------------------------------- снимки

    public static void WholeScreen(bool toFile) => _ = WholeScreenAsync(toFile);

    private static async Task WholeScreenAsync(bool toFile)
    {
        try
        {
            // Меню трея закрывается с задержкой — ждём, иначе снимок будет вместе с меню SiaEdit.
            await Task.Delay(MenuSettleMs);

            using var bmp = CaptureRect(VirtualScreen());
            await FinishAsync(bmp, toFile);
        }
        catch (Exception e)
        {
            Notice?.Invoke("Снимок экрана не получился: " + e.Message);
        }
    }

    public static void Region(bool toFile)
    {
        _ = RegionAsync(toFile);
    }

    private static async Task RegionAsync(bool toFile)
    {
        try
        {
            // Меню трея ещё закрывается — иначе оно окажется в замороженном кадре.
            await Task.Delay(MenuSettleMs);

            var screen = ScreenAtCursor() ?? throw new InvalidOperationException("нет ни одного экрана");

            // Сначала снимаем экран и замораживаем кадр, и только потом рисуем поверх него
            // затемнение и рамку. Пока идёт выделение, чужие окна уже не меняются:
            // из замороженного кадра берётся ровно то, что видит Основатель.
            using var frame = ScreenFrame.Capture(screen);

            var rect = await RegionSelector.PickAsync(frame);
            if (rect is null)
            {
                Notice?.Invoke("Выделение отменено");
                return;
            }

            using var bmp = frame.Crop(rect.Value);
            await FinishAsync(bmp, toFile);
        }
        catch (Exception e)
        {
            Notice?.Invoke("Снимок области не получился: " + e.Message);
        }
    }

    /// Снимок окна, в которое Основатель ткнёт мышью: одно нажатие — и снято то окно.
    public static void WindowUnderClick(bool toFile) => _ = WindowUnderClickAsync(toFile);

    private static async Task WindowUnderClickAsync(bool toFile)
    {
        var owner = Owner;
        var ownerWasVisible = owner?.IsVisible == true;

        // Своё окно возвращаем в любом исходе: и после снимка, и после отмены.
        void RestoreOwner()
        {
            if (ownerWasVisible && owner is not null && !owner.IsVisible) owner.Show();
        }

        try
        {
            // Меню трея закрывается первым: ждём, потом уже снимаем экран.
            await Task.Delay(MenuSettleMs);

            // Своё окно убираем с экрана: иначе оно закроет ту программу, в которую нужно ткнуть.
            if (ownerWasVisible)
            {
                owner!.Hide();
                await Task.Delay(OwnerHideMs);
            }

            var screen = ScreenAtCursor() ?? throw new InvalidOperationException("нет ни одного экрана");
            using var frame = ScreenFrame.Capture(screen);

            var point = await WindowPicker.PickAsync(frame);
            if (point is null)
            {
                RestoreOwner();
                Notice?.Invoke("Выбор окна отменён");
                return;
            }

            var rect = WindowRectAt(point.Value) ?? throw new InvalidOperationException("под курсором нет окна");
            using var bmp = frame.Crop(rect);

            // Возвращаем SiaEdit до диалога сохранения: он родитель для окна выбора файла.
            RestoreOwner();
            await FinishAsync(bmp, toFile);
        }
        catch (Exception e)
        {
            Notice?.Invoke("Снимок окна не получился: " + e.Message);
        }
        finally
        {
            RestoreOwner();
        }
    }

    private static async Task FinishAsync(Bitmap bmp, bool toFile)
    {
        if (!toFile)
        {
            CopyToClipboard(bmp);
            WriteLog("в буфер обмена");
            Notice?.Invoke("Снимок скопирован в буфер обмена");
            return;
        }

        var path = await AskWhereToSaveAsync();
        if (path is null)
        {
            WriteLog("сохранение отменено");
            Notice?.Invoke("Снимок не сохранён — выбор файла отменён");
            return;
        }

        try
        {
            bmp.Save(path, ImageFormat.Png);
        }
        catch (Exception e)
        {
            WriteLog("ошибка сохранения: " + e.Message);
            Notice?.Invoke("Не удалось сохранить снимок: " + e.Message);
            return;
        }

        WriteLog("файл: " + path);
        Notice?.Invoke("Снимок сохранён: " + path);
    }

    // ---------------------------------------------------------------- выбор окна

    /// Верхнее видимое окно под точкой: идём по z-порядку сверху вниз и берём первое,
    /// в чьи границы попала точка. Своё окно (рамку выбора) пропускаем.
    private static IntPtr TopWindowAt(PixelPoint point)
    {
        var found = IntPtr.Zero;

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            if (IsIconic(hwnd)) return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == (uint)Environment.ProcessId) return true;

            if ((GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExTransparent) != 0) return true;
            if (IsCloaked(hwnd)) return true;

            var rect = WindowRect(hwnd);
            if (rect is null) return true;

            var r = rect.Value;
            if (point.X < r.Left || point.X >= r.Right || point.Y < r.Top || point.Y >= r.Bottom) return true;

            found = hwnd;
            return false;
        }, IntPtr.Zero);

        return found;
    }

    /// Прямоугольник окна под точкой: сначала точные границы DWM, иначе обычные.
    /// Панель задач — особый случай: снимаем всю нижнюю полосу экрана вместе с тем,
    /// что лежит поверх неё (часы, плашки, оверлеи), иначе в кадр попадает пустая полоска.
    private static Rectangle? WindowRectAt(PixelPoint point)
    {
        var under = TopWindowAt(point);
        if (under == IntPtr.Zero) return null;

        var rect = WindowRect(under);
        if (rect is null) return null;

        return IsTaskbar(under) ? BottomBandWithOverlays(under, rect.Value) : rect;
    }

    /// Границы окна: точные (DWM, без тени и прозрачной рамки), иначе обычные.
    private static Rectangle? WindowRect(IntPtr hwnd)
    {
        NativeRect rect;
        if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out var dwm, Marshal.SizeOf<NativeRect>()) != 0
            || dwm.Right - dwm.Left <= 0)
        {
            if (!GetWindowRect(hwnd, out rect)) return null;
        }
        else
        {
            rect = dwm;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        return width > 0 && height > 0 ? new Rectangle(rect.Left, rect.Top, width, height) : null;
    }

    /// Панель задач Windows: основная и на втором мониторе.
    private static bool IsTaskbar(IntPtr hwnd)
    {
        var name = ClassNameOf(hwnd);
        return name is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    private static string ClassNameOf(IntPtr hwnd)
    {
        var buffer = new System.Text.StringBuilder(256);
        var length = GetClassName(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, length) : "";
    }

    /// Нижняя полоса экрана: сама панель задач плюс все верхние окна, которые через неё лежат.
    /// Так тычок по панели задач снимает нижнюю часть экрана целиком — с часами и плашками.
    private static Rectangle BottomBandWithOverlays(IntPtr taskbar, Rectangle band)
    {
        var top = band.Top;
        var left = band.Left;
        var right = band.Right;
        var bottom = band.Bottom;

        EnumWindows((hwnd, _) =>
        {
            if (hwnd == taskbar) return true;
            if (!IsWindowVisible(hwnd)) return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == (uint)Environment.ProcessId) return true;

            // Поверх панели задач рисуются только окна с верхним слоем.
            if ((GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExTopmost) == 0) return true;

            var rect = WindowRect(hwnd);
            if (rect is null) return true;
            var r = rect.Value;

            // Не пересекается с панелью по горизонтали или не доходит до её полосы — не наше.
            if (r.Right <= left || r.Left >= right) return true;
            if (r.Bottom <= band.Top) return true;

            top = Math.Min(top, r.Top);
            left = Math.Min(left, r.Left);
            right = Math.Max(right, r.Right);
            bottom = Math.Max(bottom, r.Bottom);
            return true;
        }, IntPtr.Zero);

        // За пределы экрана не выходим.
        var screen = VirtualScreen();
        var x1 = Math.Max(screen.Left, left);
        var y1 = Math.Max(screen.Top, top);
        var x2 = Math.Min(screen.Right, right);
        var y2 = Math.Min(screen.Bottom, bottom);

        return x2 > x1 && y2 > y1 ? new Rectangle(x1, y1, x2 - x1, y2 - y1) : band;
    }

    /// Окно спрятано DWM (свёрнутые UWP, «фантомные» окна) — не считается видимым.
    private static bool IsCloaked(IntPtr hwnd)
    {
        return DwmGetWindowAttributeInt(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    // ---------------------------------------------------------------- захват

    private static Rectangle VirtualScreen() =>
        new(GetSystemMetrics(SmXVirtualScreen), GetSystemMetrics(SmYVirtualScreen),
            GetSystemMetrics(SmCxVirtualScreen), GetSystemMetrics(SmCyVirtualScreen));

    /// Монитор под курсором: меню трея открывается именно на нём.
    private static Screen? ScreenAtCursor()
    {
        // Список мониторов живёт у окна (TopLevel.Screens); своё окно у программы всегда есть.
        var screens = Owner?.Screens;
        if (screens is null) return null;

        if (GetCursorPos(out var cursor))
        {
            var monitor = MonitorFromPoint(cursor, MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                var r = info.Monitor;
                foreach (var screen in screens.All)
                {
                    var b = screen.Bounds;
                    if (b.X == r.Left && b.Y == r.Top && b.Width == r.Right - r.Left && b.Height == r.Bottom - r.Top)
                        return screen;
                }
            }
        }

        return screens.Primary ?? (screens.All.Count > 0 ? screens.All[0] : null);
    }

    internal static Bitmap CaptureRect(Rectangle rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentException("Пустая область");

        var bmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    /// Локальная точка окна-рамки → физический пиксель экрана.
    internal static PixelPoint LocalToScreen(ScreenFrame frame, Point local) =>
        new(
            frame.ScreenBounds.X + (int)Math.Round(local.X * frame.Scaling),
            frame.ScreenBounds.Y + (int)Math.Round(local.Y * frame.Scaling));

    // ---------------------------------------------------------------- файл

    public static string OutputDir
    {
        get
        {
            var configured = ReadConfig("screenshot_dir");
            if (!string.IsNullOrWhiteSpace(configured)) return configured!;
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            return Path.Combine(pictures, "SiaEdit");
        }
    }

    /// Спросить у Основателя, КУДА сохранять снимок. null — выбор отменён.
    /// Нет окна или диалог не открылся — кладём в свою папку, чтобы снимок не пропал.
    private static async Task<string?> AskWhereToSaveAsync()
    {
        var suggested = $"screen_{DateTime.Now:yyyyMMdd_HH-mm-ss}.png";
        var owner = Owner;

        if (owner is not null)
        {
            try
            {
                var options = new FilePickerSaveOptions
                {
                    Title = "Куда сохранить снимок",
                    SuggestedFileName = suggested,
                    DefaultExtension = "png",
                    ShowOverwritePrompt = true,
                    FileTypeChoices = new[]
                    {
                        new FilePickerFileType("Картинка PNG") { Patterns = new[] { "*.png" } },
                        new FilePickerFileType("Все файлы") { Patterns = new[] { "*.*" } }
                    }
                };

                var picker = await Dispatcher.UIThread.InvokeAsync(() => owner.StorageProvider.SaveFilePickerAsync(options));
                if (picker is null) return null;

                var local = picker.TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(local)) return local;

                WriteLog("диалог: файл не на диске, берём папку по умолчанию");
            }
            catch (Exception e)
            {
                WriteLog("диалог сохранения: " + e.Message);
            }
        }

        return DefaultPath(suggested);
    }

    /// Запасной путь: своя папка для снимков (screenshot_dir из config.json или «Изображения»).
    private static string DefaultPath(string fileName)
    {
        var dir = OutputDir;
        Directory.CreateDirectory(dir);

        var path = Path.Combine(dir, fileName);
        var n = 1;
        while (File.Exists(path))
        {
            var stem = Path.GetFileNameWithoutExtension(fileName);
            path = Path.Combine(dir, $"{stem}_{n++}.png");
        }

        return path;
    }

    private static string? ReadConfig(string key)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(path)) return null;
            var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
            return root?[key]?.ToString();
        }
        catch { return null; }
    }

    private static void WriteLog(string text) => ProgramLog.Write("снимок: " + text);

    // ---------------------------------------------------------------- буфер обмена (CF_BITMAP)

    /// Картинка в буфер обмена как CF_DIB: так её понимают все программы Windows.
    private static void CopyToClipboard(Bitmap bmp)
    {
        var width = bmp.Width;
        var height = bmp.Height;
        var stride = width * 4;
        var imageSize = stride * height;
        var headerSize = 40;
        var total = headerSize + imageSize;

        var mem = GlobalAlloc(GmemMoveable, (UIntPtr)total);
        if (mem == IntPtr.Zero) throw new InvalidOperationException("Не хватило памяти для буфера обмена");

        try
        {
            var ptr = GlobalLock(mem);
            if (ptr == IntPtr.Zero) throw new InvalidOperationException("Не удалось получить память буфера");

            try
            {
                var info = new byte[headerSize];
                BitConverter.GetBytes(headerSize).CopyTo(info, 0);
                BitConverter.GetBytes(width).CopyTo(info, 4);
                BitConverter.GetBytes(height).CopyTo(info, 8);
                BitConverter.GetBytes((short)1).CopyTo(info, 12);
                BitConverter.GetBytes((short)32).CopyTo(info, 14);
                BitConverter.GetBytes(0).CopyTo(info, 16);
                BitConverter.GetBytes(imageSize).CopyTo(info, 20);
                BitConverter.GetBytes(2835).CopyTo(info, 24);
                BitConverter.GetBytes(2835).CopyTo(info, 28);
                BitConverter.GetBytes(0).CopyTo(info, 32);
                BitConverter.GetBytes(0).CopyTo(info, 36);
                Marshal.Copy(info, 0, ptr, headerSize);

                var data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var row = new byte[stride];
                    for (var y = 0; y < height; y++)
                    {
                        // DIB хранит строки снизу вверх.
                        var src = IntPtr.Add(data.Scan0, y * data.Stride);
                        Marshal.Copy(src, row, 0, stride);
                        Marshal.Copy(row, 0, IntPtr.Add(ptr, headerSize + (height - 1 - y) * stride), stride);
                    }
                }
                finally { bmp.UnlockBits(data); }
            }
            finally { GlobalUnlock(mem); }

            if (!OpenClipboard(IntPtr.Zero)) throw new InvalidOperationException("Буфер обмена занят другой программой");
            try
            {
                EmptyClipboard();
                if (SetClipboardData(CfDib, mem) == IntPtr.Zero)
                    throw new InvalidOperationException("Windows не приняла картинку в буфер");
                mem = IntPtr.Zero; // теперь память принадлежит буферу
            }
            finally { CloseClipboard(); }
        }
        finally
        {
            if (mem != IntPtr.Zero) GlobalFree(mem);
        }
    }

    // ---------------------------------------------------------------- Win32

    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const uint CfDib = 8;
    private const uint GmemMoveable = 0x0002;

    private const int DwmwaExtendedFrameBounds = 9;
    private const int DwmwaCloaked = 14;
    private const int GwlExStyle = -20;
    private const long WsExTopmost = 0x00000008L;
    private const long WsExTransparent = 0x00000020L;
    private const uint MonitorDefaultToNearest = 2;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out NativeRect rect, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr mem);
}

/// Замороженный кадр экрана: снят один раз, дальше по нему ходит рамка выделения,
/// а готовый снимок вырезается из этого же кадра. Содержимое чужих окон уже не влияет.
internal sealed class ScreenFrame : IDisposable
{
    private ScreenFrame(Bitmap pixels, AvaloniaBitmap display, PixelRect screenBounds, double scaling)
    {
        Pixels = pixels;
        Display = display;
        ScreenBounds = screenBounds;
        Scaling = scaling <= 0 ? 1.0 : scaling;
    }

    /// Пиксели снимка (System.Drawing) — из них вырезается область.
    public Bitmap Pixels { get; }

    /// Тот же кадр для показа в окне выделения (Avalonia).
    public AvaloniaBitmap Display { get; }

    /// Границы монитора в физических пикселях экрана.
    public PixelRect ScreenBounds { get; }

    /// Масштаб монитора (1.0 = 100%).
    public double Scaling { get; }

    public static ScreenFrame Capture(Screen screen)
    {
        var b = screen.Bounds;
        var pixels = ScreenshotTools.CaptureRect(new Rectangle(b.X, b.Y, b.Width, b.Height));

        try
        {
            using var ms = new MemoryStream();
            pixels.Save(ms, ImageFormat.Png);
            ms.Position = 0;

            return new ScreenFrame(pixels, new AvaloniaBitmap(ms), b, screen.Scaling);
        }
        catch
        {
            pixels.Dispose();
            throw;
        }
    }

    /// Вырезать область из замороженного кадра. Координаты — физические пиксели экрана.
    public Bitmap Crop(Rectangle screenRect)
    {
        var local = new Rectangle(
            screenRect.X - ScreenBounds.X,
            screenRect.Y - ScreenBounds.Y,
            screenRect.Width,
            screenRect.Height);

        local.Intersect(new Rectangle(0, 0, Pixels.Width, Pixels.Height));
        if (local.Width <= 0 || local.Height <= 0)
            throw new InvalidOperationException("Область выделения вне снимка");

        return Pixels.Clone(local, PixelFormat.Format32bppArgb);
    }

    public void Dispose()
    {
        Display.Dispose();
        Pixels.Dispose();
    }
}

/// Замороженный кадр на весь монитор: один щелчок — и известна точка, в которую ткнули.
/// Дальше ScreenshotTools находит под этой точкой окно и вырезает его из кадра.
internal sealed class WindowPicker : Window
{
    private readonly TaskCompletionSource<PixelPoint?> _result = new();
    private readonly ScreenFrame _frame;

    private WindowPicker(ScreenFrame frame)
    {
        _frame = frame;

        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        Background = ABrushes.Black;
        Cursor = new Cursor(StandardCursorType.Hand);

        var image = new AImage { Source = frame.Display, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(image, Avalonia.Media.Imaging.BitmapInterpolationMode.None);

        var dim = new Border
        {
            Background = new SolidColorBrush(AColor.FromArgb(60, 0, 0, 0)),
            IsHitTestVisible = false
        };

        var hint = new TextBlock
        {
            Text = "Ткните в окно программы · Esc — отмена",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = ABrushes.White
        };
        var hintBox = new Border
        {
            Background = new SolidColorBrush(AColor.FromArgb(160, 15, 35, 64)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 8),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Margin = new Thickness(24),
            IsHitTestVisible = false,
            Child = hint
        };

        var root = new Grid();
        root.Children.Add(image);
        root.Children.Add(dim);
        root.Children.Add(hintBox);
        Content = root;

        var scale = frame.Scaling;
        Position = frame.ScreenBounds.Position;
        Width = frame.ScreenBounds.Width / scale;
        Height = frame.ScreenBounds.Height / scale;

        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            Finish(ScreenshotTools.LocalToScreen(_frame, e.GetPosition(this)));
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Finish(null);
        };
    }

    private void Finish(PixelPoint? point)
    {
        if (_result.Task.IsCompleted) return;
        Hide();
        _result.TrySetResult(point);
        Close();
    }

    public static Task<PixelPoint?> PickAsync(ScreenFrame frame)
    {
        var picker = new WindowPicker(frame);
        picker.Show();
        picker.Activate();
        return picker._result.Task;
    }
}

/// Замороженный кадр на весь монитор: тянем мышью — и видим рамку на неподвижной картинке.
internal sealed class RegionSelector : Window
{
    private readonly TaskCompletionSource<Rectangle?> _result = new();
    private readonly ScreenFrame _frame;
    private readonly double _scale;
    private readonly double _width;
    private readonly double _height;

    private readonly Border _selection;
    private readonly Border _dimTop;
    private readonly Border _dimBottom;
    private readonly Border _dimLeft;
    private readonly Border _dimRight;

    private Point _start;
    private Point _current;
    private bool _dragging;

    private RegionSelector(ScreenFrame frame)
    {
        _frame = frame;
        _scale = frame.Scaling;
        _width = frame.ScreenBounds.Width / _scale;
        _height = frame.ScreenBounds.Height / _scale;

        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        Background = ABrushes.Black;
        Cursor = new Cursor(StandardCursorType.Cross);

        var image = new AImage { Source = frame.Display, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(image, Avalonia.Media.Imaging.BitmapInterpolationMode.None);

        _dimTop = NewDim();
        _dimBottom = NewDim();
        _dimLeft = NewDim();
        _dimRight = NewDim();

        _selection = new Border
        {
            BorderBrush = new SolidColorBrush(AColor.Parse("#1A56DB")),
            BorderThickness = new Thickness(2),
            Background = ABrushes.Transparent,
            IsVisible = false,
            IsHitTestVisible = false
        };

        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(_dimTop);
        canvas.Children.Add(_dimBottom);
        canvas.Children.Add(_dimLeft);
        canvas.Children.Add(_dimRight);
        canvas.Children.Add(_selection);

        var hint = new TextBlock
        {
            Text = "Выделите область мышью · Esc — отмена",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = ABrushes.White
        };
        var hintBox = new Border
        {
            Background = new SolidColorBrush(AColor.FromArgb(160, 15, 35, 64)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 8),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Margin = new Thickness(24),
            IsHitTestVisible = false,
            Child = hint
        };

        var root = new Grid();
        root.Children.Add(image);
        root.Children.Add(canvas);
        root.Children.Add(hintBox);
        Content = root;

        // Весь экран затемнён, пока выделения нет.
        SetRect(_dimTop, 0, 0, _width, _height);
        SetRect(_dimBottom, 0, 0, 0, 0);
        SetRect(_dimLeft, 0, 0, 0, 0);
        SetRect(_dimRight, 0, 0, 0, 0);

        Position = frame.ScreenBounds.Position;
        Width = _width;
        Height = _height;

        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

            _start = e.GetPosition(this);
            _current = _start;
            _dragging = true;
            _selection.IsVisible = true;
            UpdateSelection(_start);
        };

        PointerMoved += (_, e) =>
        {
            if (!_dragging) return;
            _current = e.GetPosition(this);
            UpdateSelection(_current);
        };

        PointerReleased += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            var rect = BuildRect(_start, _current);
            Finish(rect.Width >= 2 && rect.Height >= 2 ? rect : null);
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Finish(null);
        };
    }

    private static Border NewDim() => new()
    {
        Background = new SolidColorBrush(AColor.FromArgb(150, 0, 0, 0)),
        IsHitTestVisible = false
    };

    private void UpdateSelection(Point current)
    {
        var rect = BuildRect(_start, current);

        Canvas.SetLeft(_selection, rect.X);
        Canvas.SetTop(_selection, rect.Y);
        _selection.Width = rect.Width;
        _selection.Height = rect.Height;

        // Затемнение — четыре полосы вокруг выделения; сама область остаётся светлой.
        SetRect(_dimTop, 0, 0, _width, rect.Y);
        SetRect(_dimBottom, 0, rect.Bottom, _width, _height - rect.Bottom);
        SetRect(_dimLeft, 0, rect.Y, rect.X, rect.Height);
        SetRect(_dimRight, rect.Right, rect.Y, _width - rect.Right, rect.Height);
    }

    private static void SetRect(Border border, double x, double y, double width, double height)
    {
        Canvas.SetLeft(border, x);
        Canvas.SetTop(border, y);
        border.Width = Math.Max(0, width);
        border.Height = Math.Max(0, height);
    }

    private static Rect BuildRect(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void Finish(Rect? logical)
    {
        if (_result.Task.IsCompleted) return;

        if (logical is null)
        {
            Hide();
            _result.TrySetResult(null);
            Close();
            return;
        }

        // Окно стоит ровно по границам монитора: логические координаты × масштаб = пиксели кадра.
        var b = _frame.ScreenBounds;
        var physical = new Rectangle(
            b.X + (int)Math.Round(logical.Value.X * _scale),
            b.Y + (int)Math.Round(logical.Value.Y * _scale),
            Math.Max(1, (int)Math.Round(logical.Value.Width * _scale)),
            Math.Max(1, (int)Math.Round(logical.Value.Height * _scale)));

        Hide();
        _result.TrySetResult(physical);
        Close();
    }

    public static Task<Rectangle?> PickAsync(ScreenFrame frame)
    {
        var selector = new RegionSelector(frame);
        selector.Show();
        selector.Activate();
        return selector._result.Task;
    }
}
