using Recipe_book.Services;

namespace Recipe_book.Views.Pages;

public partial class SettingsPage : ContentPage
{
	public SettingsPage()
	{
		InitializeComponent();
		KosherSwitch.IsToggled = KosherSetting.IsOn;
	}

	private void OnKosherToggled(object sender, ToggledEventArgs e) => KosherSetting.IsOn = e.Value;

	private async void OnBackButtonClicked(object sender, EventArgs e) => await Shell.Current.GoToAsync("..");
}
