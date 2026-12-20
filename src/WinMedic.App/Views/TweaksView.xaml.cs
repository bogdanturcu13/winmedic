using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WinMedic.Core.Localization;
using WinMedic.Presentation;

namespace WinMedic.App.Views;

public partial class TweaksView : UserControl
{
    public TweaksView() => InitializeComponent();

    /// <summary>The profile menu: ready-made profiles, then import and export.</summary>
    private void OnProfilesClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TweaksViewModel vm)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = ProfilesButton, Placement = PlacementMode.Bottom };
        foreach (var profile in vm.Profiles)
        {
            var item = new MenuItem { Header = profile.Name, ToolTip = profile.Description };
            item.Click += (_, _) => vm.UseProfileCommand.Execute(profile);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }
}
