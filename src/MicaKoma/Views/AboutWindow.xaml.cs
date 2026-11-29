using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MicaKoma.ViewModels;

namespace MicaKoma.Views;

public partial class AboutWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly UpdateViewModel updates;

    internal AboutWindow(UpdateViewModel updates)
    {
        InitializeComponent();
        DataContext = this.updates = updates;
        LanguagePicker.SelectedValue = Strings.Preference;
        LanguagePicker.SelectionChanged += ChangeLanguage;
    }

    private void ChangeLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (LanguagePicker.SelectedValue is not string value || value == Strings.Preference) return;
        try { Strings.SavePreference(value); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LanguagePicker.SelectedValue = Strings.Preference;
            MessageBox.Show(this, ex.Message, Strings.Get("Language"));
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !Files.IsDropDownOpen && !LanguagePicker.IsDropDownOpen)
        {
            e.Handled = true;
            Close();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OpenRepository(object sender, RoutedEventArgs e) => Browse("");
    private void OpenIssues(object sender, RoutedEventArgs e) => Browse("/issues/new/choose");
    private void OpenRelease(object sender, RoutedEventArgs e) => Browse("/releases/latest");
    private void Browse(string path)
    {
        try { Process.Start(new ProcessStartInfo(UpdateViewModel.Repository + path) { UseShellExecute = true }); }
        catch (Win32Exception ex) { MessageBox.Show(this, ex.Message, Strings.Get("BrowserFailed")); }
    }

    private async void CheckNow(object sender, RoutedEventArgs e) => await updates.CheckAsync();
    private void ToggleAutomatic(object sender, RoutedEventArgs e) =>
        updates.SetAutomatic(((CheckBox)sender).IsChecked == true);

    private void ShowLicense(object sender, RoutedEventArgs e) => ShowFiles(["LICENSE"]);
    private void ShowNotices(object sender, RoutedEventArgs e)
    {
        try
        {
            var root = AppContext.BaseDirectory;
            var paths = Directory.GetFiles(Path.Combine(root, "third-party"), "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path)).OrderBy(path => Path.GetFileName(path) != "README.md")
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            if (paths.Length == 0) throw new FileNotFoundException(Strings.Get("NoticesMissing"));
            ShowFiles(paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, ex.Message, Strings.Get("NoticesFailed")); }
    }

    private void ShowFiles(string[] paths)
    {
        Overview.Visibility = Visibility.Collapsed;
        Documents.Visibility = Visibility.Visible;
        Files.ItemsSource = paths;
        Files.SelectedIndex = 0;
        Files.Focus();
    }

    private void SelectDocument(object sender, SelectionChangedEventArgs e)
    {
        if (Files.SelectedItem is not string path) return;
        try { DocumentText.Text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { DocumentText.Text = ex.Message; }
        DocumentText.ScrollToHome();
    }

    private void ReturnToOverview(object sender, RoutedEventArgs e)
    {
        Documents.Visibility = Visibility.Collapsed;
        Overview.Visibility = Visibility.Visible;
    }
}
