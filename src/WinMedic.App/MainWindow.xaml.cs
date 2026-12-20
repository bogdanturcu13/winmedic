using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WinMedic.Presentation;

namespace WinMedic.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Each theme can animate the page as it opens (PageEnter in its resources).
        System.ComponentModel.DependencyPropertyDescriptor
            .FromProperty(ContentControl.ContentProperty, typeof(ContentControl))
            .AddValueChanged(PageHost, (_, _) => PlayPageEnter());
    }

    private void PlayPageEnter()
    {
        if (TryFindResource("PageEnter") is System.Windows.Media.Animation.Storyboard story)
        {
            story.Begin(PageHost, true);
        }
    }

    /// <summary>
    /// The pages and the footer (About) are two lists but one navigation: selecting in one clears the other,
    /// so only one item ever looks selected.
    /// </summary>
    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.AddedItems[0] is not NavItem item)
        {
            return;
        }

        var other = ReferenceEquals(sender, MainNav) ? FooterNav : MainNav;
        // SetCurrentValue keeps the OneWay binding on the other list alive.
        other.SetCurrentValue(Selector.SelectedItemProperty, null);
        if (DataContext is MainViewModel vm)
        {
            vm.Selected = item;
        }
    }
}
