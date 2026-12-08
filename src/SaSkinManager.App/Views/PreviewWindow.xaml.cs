using System.Windows;
using System.Windows.Input;
using SaSkinManager.App.Services;

namespace SaSkinManager.App.Views;

/// <summary>Os dois modelos em tamanho grande, girando juntos. Esc fecha.</summary>
public partial class PreviewWindow : Window
{
    public PreviewWindow()
    {
        InitializeComponent();
        DarkTitleBar.Attach(this);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
