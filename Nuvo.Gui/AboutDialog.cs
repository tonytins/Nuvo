using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Nuvo.Gui.Tabs;

namespace Nuvo.Gui;

/// <summary>Says which Nuvo this is: its icon, name, version, and license.</summary>
public sealed class AboutDialog : Window
{
    public AboutDialog()
    {
        Title = Words.Get(TextKeys.AboutTitle);
        Width = 320;
        Classes.Add("dialog");
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Button close = new() { Content = Words.Get(TextKeys.WindowClose), IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 12, 0, 0) };
        close.Click += (_, _) => Close();

        using var icon = AssetLoader.Open(new Uri("avares://Nuvo/Assets/icons/nuvo.ico"));
        Content = new StackPanel
        {
            Margin = new(24),
            Spacing = 8,
            Children =
            {
                new Image { Source = new Bitmap(icon), Width = 96, Height = 96 },
                new TextBlock { Text = Words.Get(TextKeys.AppName), FontSize = Tokens.Hero, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center },
                new TextBlock { Text = Words.Get(TextKeys.StartVersion, StartPage.Version), IsVisible = StartPage.Version.Length > 0, TextAlignment = TextAlignment.Center },
                new TextBlock { Text = Words.Get(TextKeys.AboutLicense), Classes = { "secondary" }, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                close,
            },
        };
    }
}
