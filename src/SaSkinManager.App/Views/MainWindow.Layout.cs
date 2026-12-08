using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SaSkinManager.Core;

namespace SaSkinManager.App.Views;

/// <summary>Painéis que o usuário pode reordenar e redimensionar, e a gaveta "Instaladas"; tudo fica salvo.</summary>
public partial class MainWindow
{
    private static readonly Dictionary<string, (double Weight, double Min)> PanelDefaults = new()
    {
        ["chars"] = (5, 270),
        ["preview"] = (5, 400),
        ["skins"] = (3.4, 270),
    };

    private static double Weight(string key) =>
        App.Settings.PanelSizes.TryGetValue(key, out var w) && w > 0 && double.IsFinite(w) ? w : PanelDefaults[key].Weight;

    private Dictionary<string, FrameworkElement> PanelElements => new()
    {
        ["chars"] = PanelChars,
        ["preview"] = PanelPreview,
        ["skins"] = PanelSkins,
    };

    private static List<string> PanelOrder => LayoutOrder.Normalize(App.Settings.PanelOrder, LayoutOrder.Panels);

    private void ApplyLayout()
    {
        ApplyPanels();
        ApplyDrawer();
    }

    private void ApplyPanels()
    {
        var order = PanelOrder;
        var elements = PanelElements;
        for (int i = 0; i < order.Count; i++)
        {
            var column = SwapGrid.ColumnDefinitions[i * 2];
            column.MinWidth = PanelDefaults[order[i]].Min;
            column.Width = new GridLength(Weight(order[i]), GridUnitType.Star);
            Grid.SetColumn(elements[order[i]], i * 2);
            Grid.SetColumn(Covers[order[i]], i * 2);
        }
    }

    private void MovePanelTo(string key, int index)
    {
        var order = PanelOrder;
        var moved = LayoutOrder.MoveTo(order, key, index);
        if (moved.SequenceEqual(order)) return;
        App.Settings.PanelOrder = moved;
        App.Settings.Save(App.Paths);
        ApplyPanels();
        QueueVisibleTiles();
    }

    private void PanelLeft_Click(object sender, RoutedEventArgs e) => MovePanel(sender, -1);
    private void PanelRight_Click(object sender, RoutedEventArgs e) => MovePanel(sender, 1);

    private void MovePanel(object sender, int step)
    {
        if (sender is Button { Tag: string key }) MovePanelTo(key, PanelOrder.IndexOf(key) + step);
    }

    // ---- arrastar um painel sobre outro (modo Layout) ----

    private Dictionary<string, FrameworkElement> Covers => new()
    {
        ["chars"] = CoverChars,
        ["preview"] = CoverPreview,
        ["skins"] = CoverSkins,
    };

    /// <summary>Posição (0, 1 ou 2) da coluna que está embaixo do mouse.</summary>
    private int PanelUnderMouse()
    {
        var widths = Enumerable.Range(0, 3).Select(i => SwapGrid.ColumnDefinitions[i * 2].ActualWidth).ToList();
        return LayoutOrder.IndexAt(Mouse.GetPosition(SwapGrid).X, widths, SwapGrid.ColumnDefinitions[1].ActualWidth);
    }

    private void Panel_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is Thumb { Tag: string key }) Covers[key].Opacity = 0.6;
    }

    /// <summary>Destaca o lugar onde o painel vai cair.</summary>
    private void Panel_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not Thumb { Tag: string key }) return;
        var order = PanelOrder;
        var covers = Covers;
        int target = PanelUnderMouse();
        for (int i = 0; i < order.Count; i++)
            covers[order[i]].Opacity = order[i] == key ? 0.6 : 1;
        for (int i = 0; i < order.Count; i++)
            covers[order[i]].Margin = new Thickness(0, i == target && order[i] != key ? 14 : 0, 0, 0);
    }

    private void Panel_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is not Thumb { Tag: string key }) return;
        foreach (var cover in Covers.Values)
        {
            cover.Opacity = 1;
            cover.Margin = default;
        }
        if (!e.Canceled) MovePanelTo(key, PanelUnderMouse());
    }

    /// <summary>Guarda a largura atual de cada painel como proporção.</summary>
    private void Splitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        var order = PanelOrder;
        for (int i = 0; i < order.Count; i++)
            App.Settings.PanelSizes[order[i]] = Math.Round(SwapGrid.ColumnDefinitions[i * 2].ActualWidth / 100, 3);
        App.Settings.Save(App.Paths);
        QueueVisibleTiles();
    }

    // ---- gaveta "Instaladas" ----

    private void ApplyDrawer()
    {
        bool open = _vm.DrawerOpen;
        DrawerContent.Visibility = DrawerSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        var row = MainArea.RowDefinitions[2];
        row.Height = open ? new GridLength(Math.Clamp(App.Settings.DrawerHeight, 140, 600)) : GridLength.Auto;
        row.MinHeight = open ? 140 : 0;
        Drawer.Margin = new Thickness(0, open ? 0 : 8, 0, 0);
    }

    private void Drawer_Click(object sender, RoutedEventArgs e)
    {
        _vm.DrawerOpen = !_vm.DrawerOpen;
        ApplyDrawer();
        if (_vm.DrawerOpen) _vm.RefreshConflicts();
        QueueVisibleTiles();
    }

    private void Drawer_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        App.Settings.DrawerHeight = Math.Round(MainArea.RowDefinitions[2].ActualHeight);
        App.Settings.Save(App.Paths);
        QueueVisibleTiles();
    }

    private void Profiles_Click(object sender, RoutedEventArgs e) => new ProfilesWindow(_vm) { Owner = this }.ShowDialog();

    private void Enlarge_Click(object sender, RoutedEventArgs e) => new PreviewWindow { Owner = this, DataContext = _vm }.Show();
}
