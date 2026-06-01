using System;
using Windows.Foundation;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace PhotoEditor
{
    public sealed partial class HistoryPage : Page
    {
        public HistoryPage()
        {
            this.InitializeComponent();

            // Sets the preferred app window size.
            ApplicationView.PreferredLaunchViewSize = new Size(1280, 720);

            // Tells the app to launch using the preferred size above.
            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;

            // Loads the current image history into the eight history buttons.
            LoadHistoryButtons();
        }

        private async void LoadHistoryButtons()
        {
            // Stores all eight history buttons in an array so they can be filled with a loop.
            Button[] buttons =
            {
                HistoryButton1,
                HistoryButton2,
                HistoryButton3,
                HistoryButton4,
                HistoryButton5,
                HistoryButton6,
                HistoryButton7,
                HistoryButton8
            };

            // Loop through all history slots and update the matching button background.
            for (int i = 0; i < buttons.Length; i++)
            {
                // Get the saved image bytes for this history slot.
                var bytes = ImageHistory.GetBytes(i);

                // If this slot is empty, leave the button as EmptySlot.png.
                if (bytes == null)
                    continue;

                // Convert the saved image bytes into a BitmapImage that XAML can display.
                var bitmap = await ImageHistory.CreateBitmapImageAsync(bytes);

                // Use the history image as the button background.
                buttons[i].Background = new ImageBrush
                {
                    ImageSource = bitmap,
                    Stretch = Stretch.UniformToFill
                };
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            // When leaving with the back button, select the latest edited image.
            // This prevents the previous page from loading an older image or no image.
            ImageHistory.SelectLatest();

            // Get the page that opened HistoryPage.
            // If it was not set, default to StartPage.
            Type returnPage = ImageHistory.ReturnPageType ?? typeof(StartPage);

            // Return directly to the page that opened HistoryPage.
            Frame.Navigate(returnPage);
        }

        private void HistoryButton1_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 1.
            SelectHistoryImage(0);
        }

        private void HistoryButton2_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 2.
            SelectHistoryImage(1);
        }

        private void HistoryButton3_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 3.
            SelectHistoryImage(2);
        }

        private void HistoryButton4_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 4.
            SelectHistoryImage(3);
        }

        private void HistoryButton5_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 5.
            SelectHistoryImage(4);
        }

        private void HistoryButton6_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 6.
            SelectHistoryImage(5);
        }

        private void HistoryButton7_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 7.
            SelectHistoryImage(6);
        }

        private void HistoryButton8_Click(object sender, RoutedEventArgs e)
        {
            // Select history slot 8.
            SelectHistoryImage(7);
        }

        private void SelectHistoryImage(int index)
        {
            // Do nothing if the clicked history slot is empty.
            if (ImageHistory.GetBytes(index) == null)
                return;

            // Make the clicked history slot the selected image.
            ImageHistory.Select(index);

            // Return to the page that opened HistoryPage.
            NavigateBackToReturnPage();
        }

        private void NavigateBackToReturnPage()
        {
            // Get the page that opened HistoryPage.
            // If it was not set, default to StartPage.
            Type returnPage = ImageHistory.ReturnPageType ?? typeof(StartPage);

            // If the user came from StartPage and selected an image,
            // they should go to ToolsPage so they can edit that image.
            if (returnPage == typeof(StartPage))
            {
                Frame.Navigate(typeof(ToolsPage));
            }
            else
            {
                // Otherwise, return to the page that opened HistoryPage.
                Frame.Navigate(returnPage);
            }
        }
    }
}