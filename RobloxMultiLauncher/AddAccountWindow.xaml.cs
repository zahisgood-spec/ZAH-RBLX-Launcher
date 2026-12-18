using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

public partial class AddAccountWindow : Window
{
    public AccountData? Result { get; private set; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public AddAccountWindow() => InitializeComponent();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        int on = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        AddBtn.IsEnabled = false;
        Msg.Text = "驗證中…";
        try
        {
            string cookie = RobloxAuth.NormalizeCookie(CookieBox.Password);
            var user = await RobloxAuth.GetUserAsync(cookie);
            Result = new AccountData
            {
                Name = user.Name, DisplayName = user.DisplayName, UserId = user.Id,
                Note = NoteBox.Text.Trim(),
                Cookie = AccountStore.Encrypt(cookie),
            };
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Msg.Text = ex.Message;
            AddBtn.IsEnabled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
