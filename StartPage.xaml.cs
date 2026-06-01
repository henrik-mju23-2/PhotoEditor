using SixLabors.ImageSharp.PixelFormats;
using System;
using System.IO;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace PhotoEditor
{
    public sealed partial class StartPage : Page
    {
        public StartPage()
        {
            this.InitializeComponent();

            // Sets the preferred app window size.
            ApplicationView.PreferredLaunchViewSize = new Size(1280, 720);

            // Tells the app to launch using the preferred size above.
            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;

            // Hide the dark overlay used behind the information popup.
            BlurRectangle.Visibility = Visibility.Collapsed;
        }

        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            // Open the information popup.
            InformationPopUp.IsOpen = true;

            // Show the dark overlay behind the popup.
            BlurRectangle.Visibility = Visibility.Visible;
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            // Close the information popup.
            InformationPopUp.IsOpen = false;

            // Hide the dark overlay.
            BlurRectangle.Visibility = Visibility.Collapsed;
        }

        private void TitleText_SelectionChanged(object sender, RoutedEventArgs e)
        {
            // This handler is currently unused.
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            // Tell HistoryPage that the user came from StartPage.
            // If the user picks a history image, HistoryPage will send them to ToolsPage.
            ImageHistory.ReturnPageType = typeof(StartPage);

            // Navigate to the history page.
            Frame.Navigate(typeof(HistoryPage));
        }

        private void ToolsButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to the main tools page.
            Frame.Navigate(typeof(ToolsPage));
        }

        private async void UploadButton_Click(object sender, RoutedEventArgs e)
        {
            // Create a file picker for choosing an image.
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                ViewMode = PickerViewMode.Thumbnail
            };

            // Supported upload formats.
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".bmp");
            picker.FileTypeFilter.Add(".tif");
            picker.FileTypeFilter.Add(".tiff");
            picker.FileTypeFilter.Add(".webp");

            // Show the picker and store the chosen file.
            StorageFile originalFile = await picker.PickSingleFileAsync();

            // Stop if the user cancels the picker.
            if (originalFile == null)
                return;

            // Store the uploaded file globally so other pages can save back to it.
            ImageHistory.OriginalFile = originalFile;

            // Open the chosen file for reading.
            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            using (var image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream))
            {
                // Add the uploaded image as the first/latest history image.
                await ImageHistory.AddAsync(image);
            }

            // After uploading, go directly to ToolsPage.
            Frame.Navigate(typeof(ToolsPage));
        }
    }
}