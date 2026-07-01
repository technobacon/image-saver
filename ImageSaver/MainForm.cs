using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ImageSaver;

public class MainForm : Form
{
    private const int HotkeyId = 0xB33F;
    private const uint ModControl = 0x0002;
    private const uint ModAlt = 0x0001;
    private const uint VkV = 0x56;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly AppSettings _settings;
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _hotkeyMenuItem;
    private readonly Label _folderLabel;
    private readonly Panel _dropPanel;
    private readonly Label _dropHintLabel;

    private bool _isExiting;
    private bool _hotkeyRegistered;
    private bool _hasShownTrayHint;

    public MainForm()
    {
        _settings = AppSettings.Load();
        EnsureSaveFolder();

        Text = "Image Saver";
        ClientSize = new Size(440, 300);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        AllowDrop = true;

        var topPanel = new Panel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(10) };
        _folderLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoEllipsis = true,
            Text = $"Saving to: {_settings.SaveFolder}",
            Height = 20,
        };
        var changeFolderButton = new Button
        {
            Text = "Change Folder...",
            Dock = DockStyle.Bottom,
            Height = 26,
        };
        changeFolderButton.Click += (_, _) => ChangeSaveFolder();
        topPanel.Controls.Add(changeFolderButton);
        topPanel.Controls.Add(_folderLabel);

        _dropHintLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "Drag && drop a file, or an image straight off a webpage, here\n" +
                   "or press Ctrl+V to paste a screenshot\n\n" +
                   "Global hotkey Ctrl+Alt+V also works while minimized to the tray.",
        };
        _dropPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.WhiteSmoke,
            AllowDrop = true,
        };
        _dropPanel.Controls.Add(_dropHintLabel);
        _dropPanel.DragEnter += DropPanel_DragEnter;
        _dropPanel.DragLeave += DropPanel_DragLeave;
        _dropPanel.DragDrop += DropPanel_DragDrop;

        Controls.Add(_dropPanel);
        Controls.Add(topPanel);

        KeyDown += MainForm_KeyDown;
        Resize += MainForm_Resize;
        FormClosing += MainForm_FormClosing;

        _hotkeyMenuItem = new ToolStripMenuItem("Global Hotkey (Ctrl+Alt+V)")
        {
            CheckOnClick = true,
            Checked = _settings.GlobalHotkeyEnabled,
        };
        _hotkeyMenuItem.CheckedChanged += HotkeyMenuItem_CheckedChanged;

        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.Add("Open", null, (_, _) => ShowFromTray());
        contextMenu.Items.Add("Change Save Folder...", null, (_, _) => ChangeSaveFolder());
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(_hotkeyMenuItem);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add("Exit", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Image Saver",
            Visible = true,
            ContextMenuStrip = contextMenu,
        };
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_settings.GlobalHotkeyEnabled)
        {
            TryRegisterHotkey();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            TrySaveClipboardImage();
        }

        base.WndProc(ref m);
    }

    private void TryRegisterHotkey()
    {
        _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, ModControl | ModAlt, VkV);
        if (!_hotkeyRegistered)
        {
            _trayIcon.ShowBalloonTip(4000, "Image Saver",
                "Could not register the global Ctrl+Alt+V hotkey (it may be in use by another app).",
                ToolTipIcon.Warning);
        }
    }

    private void HotkeyMenuItem_CheckedChanged(object? sender, EventArgs e)
    {
        _settings.GlobalHotkeyEnabled = _hotkeyMenuItem.Checked;
        _settings.Save();

        if (_settings.GlobalHotkeyEnabled)
        {
            if (!_hotkeyRegistered)
            {
                TryRegisterHotkey();
            }
        }
        else if (_hotkeyRegistered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _hotkeyRegistered = false;
        }
    }

    private void EnsureSaveFolder()
    {
        if (string.IsNullOrWhiteSpace(_settings.SaveFolder) || !Directory.Exists(_settings.SaveFolder))
        {
            var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            _settings.SaveFolder = Path.Combine(picturesFolder, "ImageSaver");
            Directory.CreateDirectory(_settings.SaveFolder);
            _settings.Save();
        }
    }

    private void ChangeSaveFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder where dropped and pasted images will be saved.",
            SelectedPath = _settings.SaveFolder,
            ShowNewFolderButton = true,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _settings.SaveFolder = dialog.SelectedPath;
            _settings.Save();
            _folderLabel.Text = $"Saving to: {_settings.SaveFolder}";
        }
    }

    private void MainForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.V)
        {
            e.Handled = true;
            TrySaveClipboardImage();
        }
    }

    private void MainForm_Resize(object? sender, EventArgs e)
    {
        if (WindowState == FormWindowState.Minimized)
        {
            Hide();
            if (!_hasShownTrayHint)
            {
                _hasShownTrayHint = true;
                _trayIcon.ShowBalloonTip(3000, "Image Saver",
                    "Still running in the tray. Ctrl+Alt+V keeps working from anywhere.",
                    ToolTipIcon.Info);
            }
        }
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_isExiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            WindowState = FormWindowState.Minimized;
        }
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        if (_hotkeyRegistered)
        {
            UnregisterHotKey(Handle, HotkeyId);
        }
        _trayIcon.Visible = false;
        Application.Exit();
    }

    private void DropPanel_DragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data is not null && (e.Data.GetDataPresent(DataFormats.FileDrop) ||
                                    e.Data.GetDataPresent(DataFormats.Bitmap) ||
                                    VirtualFileDataExtractor.IsAvailable(e.Data)))
        {
            e.Effect = DragDropEffects.Copy;
            _dropPanel.BackColor = Color.LightSteelBlue;
        }
        else
        {
            e.Effect = DragDropEffects.None;
        }
    }

    private void DropPanel_DragLeave(object? sender, EventArgs e)
    {
        _dropPanel.BackColor = Color.WhiteSmoke;
    }

    private void DropPanel_DragDrop(object? sender, DragEventArgs e)
    {
        _dropPanel.BackColor = Color.WhiteSmoke;

        if (e.Data is null)
        {
            return;
        }

        var savedCount = 0;

        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            foreach (var path in paths)
            {
                if (SaveDroppedFile(path))
                {
                    savedCount++;
                }
            }
        }
        else if (VirtualFileDataExtractor.IsAvailable(e.Data))
        {
            foreach (var (fileName, bytes) in VirtualFileDataExtractor.Extract(e.Data))
            {
                if (SaveVirtualFile(fileName, bytes))
                {
                    savedCount++;
                }
            }
        }
        else if (e.Data.GetDataPresent(DataFormats.Bitmap))
        {
            if (e.Data.GetData(DataFormats.Bitmap) is Image image)
            {
                SaveImageAsPng(image, NewScreenshotName());
                savedCount++;
            }
        }

        if (savedCount == 0)
        {
            _trayIcon.ShowBalloonTip(3000, "Image Saver", "Nothing was saved.", ToolTipIcon.Warning);
        }
    }

    private bool SaveDroppedFile(string sourcePath)
    {
        try
        {
            if (Directory.Exists(sourcePath))
            {
                return false;
            }

            try
            {
                using var image = Image.FromFile(sourcePath);
                var baseName = Path.GetFileNameWithoutExtension(sourcePath);
                SaveImageAsPng(image, baseName);
                return true;
            }
            catch (OutOfMemoryException)
            {
                // Image.FromFile throws OutOfMemoryException for files that are not valid images.
                CopyFileAsIs(sourcePath);
                return true;
            }
        }
        catch (Exception ex)
        {
            _trayIcon.ShowBalloonTip(4000, "Image Saver", $"Failed to save {Path.GetFileName(sourcePath)}: {ex.Message}", ToolTipIcon.Error);
            return false;
        }
    }

    private void CopyFileAsIs(string sourcePath)
    {
        var destination = GetUniqueFilePath(Path.GetFileNameWithoutExtension(sourcePath), Path.GetExtension(sourcePath));
        File.Copy(sourcePath, destination, overwrite: false);
        NotifySaved(destination);
    }

    private bool SaveVirtualFile(string fileName, byte[] bytes)
    {
        try
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                using var image = Image.FromStream(stream);
                var baseName = string.IsNullOrWhiteSpace(fileName) ? NewScreenshotName() : Path.GetFileNameWithoutExtension(fileName);
                SaveImageAsPng(image, baseName);
                return true;
            }
            catch
            {
                // Not a recognizable image; save the raw bytes with their original name/extension.
                var baseName = Path.GetFileNameWithoutExtension(fileName);
                var extension = Path.GetExtension(fileName);
                if (string.IsNullOrWhiteSpace(baseName)) baseName = NewScreenshotName();
                if (string.IsNullOrWhiteSpace(extension)) extension = ".bin";

                var destination = GetUniqueFilePath(baseName, extension);
                File.WriteAllBytes(destination, bytes);
                NotifySaved(destination);
                return true;
            }
        }
        catch (Exception ex)
        {
            _trayIcon.ShowBalloonTip(4000, "Image Saver", $"Failed to save {fileName}: {ex.Message}", ToolTipIcon.Error);
            return false;
        }
    }

    private void TrySaveClipboardImage()
    {
        try
        {
            if (Clipboard.ContainsImage())
            {
                using var image = Clipboard.GetImage();
                if (image is not null)
                {
                    SaveImageAsPng(image, NewScreenshotName());
                    return;
                }
            }

            var dataObject = Clipboard.GetDataObject();
            if (VirtualFileDataExtractor.IsAvailable(dataObject))
            {
                var savedAny = false;
                foreach (var (fileName, bytes) in VirtualFileDataExtractor.Extract(dataObject!))
                {
                    if (SaveVirtualFile(fileName, bytes))
                    {
                        savedAny = true;
                    }
                }

                if (savedAny)
                {
                    return;
                }
            }

            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                var savedAny = false;
                foreach (var path in files)
                {
                    if (path is not null && SaveDroppedFile(path))
                    {
                        savedAny = true;
                    }
                }

                if (savedAny)
                {
                    return;
                }
            }

            _trayIcon.ShowBalloonTip(3000, "Image Saver", "Clipboard does not contain an image.", ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            _trayIcon.ShowBalloonTip(4000, "Image Saver", $"Failed to paste image: {ex.Message}", ToolTipIcon.Error);
        }
    }

    private void SaveImageAsPng(Image image, string baseName)
    {
        var destination = GetUniqueFilePath(baseName, ".png");
        image.Save(destination, ImageFormat.Png);
        NotifySaved(destination);
    }

    private void NotifySaved(string destination)
    {
        _trayIcon.ShowBalloonTip(3000, "Image Saver", $"Saved {Path.GetFileName(destination)}", ToolTipIcon.Info);
    }

    private static string NewScreenshotName() => $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}";

    private string GetUniqueFilePath(string baseName, string extension)
    {
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = NewScreenshotName();
        }

        var path = Path.Combine(_settings.SaveFolder, baseName + extension);
        var counter = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(_settings.SaveFolder, $"{baseName} ({counter}){extension}");
            counter++;
        }

        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _trayIcon.Dispose();
        }

        base.Dispose(disposing);
    }
}
