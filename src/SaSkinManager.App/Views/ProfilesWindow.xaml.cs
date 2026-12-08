using System.Windows;
using SaSkinManager.App.Services;
using SaSkinManager.App.ViewModels;

namespace SaSkinManager.App.Views;

public partial class ProfilesWindow : Window
{
    public ProfilesWindow(MainViewModel vm)
    {
        InitializeComponent();
        DarkTitleBar.Attach(this);
        vm.OpenProfiles();
        DataContext = vm;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
