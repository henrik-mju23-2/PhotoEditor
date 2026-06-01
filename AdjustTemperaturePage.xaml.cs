using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public sealed partial class AdjustTemperaturePage : Page
    {
        // Stores the image file selected from this page.
        private StorageFile originalFile;

        // Stores the current editable ImageSharp image.
        private ImageSharpImage image;

        // Stores the image state that temperature previews are based on.
        // This prevents temperature changes from stacking repeatedly while the slider moves.
        private ImageSharpImage temperatureBaseImage;

        // Stores the temporary PNG file that is passed to the Windows share UI.
        private StorageFile imageFileToShare;

        public AdjustTemperaturePage()
        {
            this.InitializeComponent();

            // Sets the preferred window size for the app.
            ApplicationView.PreferredLaunchViewSize =
                new Windows.Foundation.Size(1280, 720);

            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;

            // Updates preview clipping whenever the image container changes size.
            ImageContainer.SizeChanged += ImageContainer_SizeChanged;

            // Hide save popup overlay and status text when the page is created.
            SaveBlurRectangle.Visibility = Visibility.Collapsed;
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Hide export/share popup overlay and status text when the page is created.
            ExportBlurRectangle.Visibility = Visibility.Collapsed;
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Register this page for Windows share requests.
            DataTransferManager.GetForCurrentView().DataRequested += AdjustTemperaturePage_DataRequested;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Get the globally remembered original file so Save works across pages.
            originalFile = ImageHistory.OriginalFile;

            // If no image has been uploaded or selected from history, there is nothing to load.
            if (ImageHistory.SelectedImageBytes == null)
                return;

            // Load the currently selected history image into this page.
            await LoadImageFromBytesAsync(ImageHistory.SelectedImageBytes);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            // Unregister the share event so this page does not add duplicate handlers.
            DataTransferManager.GetForCurrentView().DataRequested -= AdjustTemperaturePage_DataRequested;

            base.OnNavigatedFrom(e);
        }

        private void ImageContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Clip the image preview so it cannot draw outside the preview container.
            ImageContainer.Clip = new RectangleGeometry
            {
                Rect = new Windows.Foundation.Rect(
                    0,
                    0,
                    ImageContainer.ActualWidth,
                    ImageContainer.ActualHeight)
            };
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            // Return to ToolsPage.
            Frame.Navigate(typeof(ToolsPage));
        }

        private async void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            // Move one step backward in global image history.
            byte[] bytes = ImageHistory.Undo();

            if (bytes == null)
                return;

            // Load the undo result into this page.
            await LoadImageFromBytesAsync(bytes);
        }

        private async void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            // Move one step forward in global image history.
            byte[] bytes = ImageHistory.Redo();

            if (bytes == null)
                return;

            // Load the redo result into this page.
            await LoadImageFromBytesAsync(bytes);
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            // Tell HistoryPage to return to AdjustTemperaturePage after a history image is chosen.
            ImageHistory.ReturnPageType = typeof(AdjustTemperaturePage);

            Frame.Navigate(typeof(HistoryPage));
        }

        private void SaveFileButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Clear old save status text.
            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Open the save confirmation popup.
            SaveBlurRectangle.Visibility = Visibility.Visible;
            SavePopUp.IsOpen = true;
        }

        private void SaveNoButton_Click(object sender, RoutedEventArgs e)
        {
            // Close the save popup without saving.
            CloseSavePopup();
        }

        private async void SaveYesButton_Click(object sender, RoutedEventArgs e)
        {
            // Prefer the globally stored original file, then fall back to this page's uploaded file.
            StorageFile fileToSave = ImageHistory.OriginalFile ?? originalFile;

            // Stop if there is no image or no target file.
            if (image == null || fileToSave == null)
                return;

            // Overwrite the original file with the current image.
            await SaveImageToFileAsync(fileToSave);

            // Refresh the temperature base so future slider previews start from the saved state.
            temperatureBaseImage?.Dispose();
            temperatureBaseImage = image.Clone();

            // Show save confirmation.
            SaveStatusText.Text =
                "Saved changes to " + fileToSave.Name + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private async void SaveAsCopyButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Open a save picker so the user can choose name and location for a PNG copy.
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                SuggestedFileName = GetSuggestedCopyName()
            };

            // Save as copy uses PNG, same as RotatePage.
            picker.FileTypeChoices.Add(
                "PNG image",
                new List<string> { ".png" });

            // Show the save picker.
            StorageFile copyFile = await picker.PickSaveFileAsync();

            // Stop if the user cancels the picker.
            if (copyFile == null)
                return;

            // Save the current image to the selected copy file.
            await SaveImageToFileAsync(copyFile);

            // Show copy-save confirmation.
            SaveStatusText.Text =
                "Saved changes " + GetOriginalFileName() +
                " as a copy named " + copyFile.Name +
                " to " + GetDirectoryText(copyFile) + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private void SaveDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Close the save popup using the X/back button.
            CloseSavePopup();
        }

        private void CloseSavePopup()
        {
            // Hide the popup and blur overlay.
            SavePopUp.IsOpen = false;
            SaveBlurRectangle.Visibility = Visibility.Collapsed;

            // Reset status text so it is hidden next time the popup opens.
            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;
        }

        private void LinkExportButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Pre-fill the export name box with the uploaded file name without extension.
            ExportFileNameTextBox.Text = GetExportBaseName();

            // Default export format is PNG.
            ExportFormatComboBox.SelectedIndex = 0;

            // Clear old export status text.
            ExportStatusText.Text = "";
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Open export/share popup.
            ExportBlurRectangle.Visibility = Visibility.Visible;
            ExportPopUp.IsOpen = true;
        }

        private async void ShareButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Create a temporary PNG file for Windows sharing.
            imageFileToShare =
                await ApplicationData.Current.TemporaryFolder.CreateFileAsync(
                    GetExportBaseName() + "_shared.png",
                    CreationCollisionOption.ReplaceExisting);

            // Save the current image into that temporary share file.
            await SaveImageToFileAsync(imageFileToShare);

            // Open the Windows share panel.
            DataTransferManager.ShowShareUI();
        }

        private void AdjustTemperaturePage_DataRequested(
            DataTransferManager sender,
            DataRequestedEventArgs args)
        {
            // Windows calls this method when it needs the data to share.
            DataRequest request = args.Request;

            // Set the title and description shown by the share UI.
            request.Data.Properties.Title = "Edited image";
            request.Data.Properties.Description = "Share the edited image.";

            // Attach the temporary image file if it exists.
            if (imageFileToShare != null)
            {
                request.Data.SetStorageItems(new[] { imageFileToShare });
            }
        }

        private async void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Get the selected export extension and human-readable format name.
            string selectedExtension = GetSelectedExportExtension();
            string selectedFormatName = GetSelectedExportFormatName();

            // Read the file name entered by the user.
            string fileName = ExportFileNameTextBox.Text.Trim();

            // Use a default name if the user left the box empty.
            if (string.IsNullOrWhiteSpace(fileName))
                fileName = GetExportBaseName();

            // Remove an extension if the user typed one manually.
            fileName = Path.GetFileNameWithoutExtension(fileName);

            // Open a save picker configured for the selected export format.
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                SuggestedFileName = fileName
            };

            // Only show the selected file type in the picker.
            picker.FileTypeChoices.Add(
                selectedFormatName + " image",
                new List<string> { selectedExtension });

            // Show picker.
            StorageFile exportFile = await picker.PickSaveFileAsync();

            // Stop if the user cancels.
            if (exportFile == null)
                return;

            // Save with the correct encoder for the selected export format.
            await ExportImageToFileAsync(exportFile, selectedExtension);

            // Show export confirmation.
            ExportStatusText.Text =
                "Saved " + exportFile.Name +
                " to " + GetDirectoryText(exportFile) + ".";

            ExportStatusText.Visibility = Visibility.Visible;
        }

        private void ExportDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Close the export popup using the X/back button.
            CloseExportPopup();
        }

        private void CloseExportPopup()
        {
            // Hide popup and blur overlay.
            ExportPopUp.IsOpen = false;
            ExportBlurRectangle.Visibility = Visibility.Collapsed;

            // Reset status text so it starts hidden next time.
            ExportStatusText.Text = "";
            ExportStatusText.Visibility = Visibility.Collapsed;
        }

        private string GetSelectedExportExtension()
        {
            // Read the selected ComboBox item.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            // Fallback to PNG if no item is selected.
            if (selectedItem == null || selectedItem.Tag == null)
                return ".png";

            // The file extension is stored in the ComboBoxItem Tag.
            return selectedItem.Tag.ToString();
        }

        private string GetSelectedExportFormatName()
        {
            // Read the selected ComboBox item.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            // Fallback to PNG if no item is selected.
            if (selectedItem == null || selectedItem.Content == null)
                return "PNG";

            // The visible format name is stored in Content.
            return selectedItem.Content.ToString();
        }

        private string GetExportBaseName()
        {
            // Prefer the globally remembered original file, then the local file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback if there is no uploaded file.
            if (file == null)
                return "Exported image";

            // Return the original file name without extension.
            return Path.GetFileNameWithoutExtension(file.Name);
        }

        private async Task ExportImageToFileAsync(StorageFile file, string extension)
        {
            // Open the selected export file for writing.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                // Clear any existing file content.
                netStream.SetLength(0);

                // Normalize the extension for comparison.
                extension = extension.ToLower();

                // Use the correct ImageSharp encoder for the selected format.
                if (extension == ".jpg" || extension == ".jpeg")
                {
                    await image.SaveAsync(netStream, new JpegEncoder());
                }
                else if (extension == ".bmp")
                {
                    await image.SaveAsync(netStream, new BmpEncoder());
                }
                else if (extension == ".tif" || extension == ".tiff")
                {
                    await image.SaveAsync(netStream, new TiffEncoder());
                }
                else if (extension == ".webp")
                {
                    await image.SaveAsync(netStream, new WebpEncoder());
                }
                else
                {
                    await image.SaveAsync(netStream, new PngEncoder());
                }

                // Ensure all bytes are written.
                await netStream.FlushAsync();
            }
        }

        private async Task SaveImageToFileAsync(StorageFile file)
        {
            // Open the target file for writing.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                // Clear any existing file content.
                netStream.SetLength(0);

                // Save normal Save/Save as copy/share output as PNG.
                await image.SaveAsync(netStream, new PngEncoder());

                // Ensure all bytes are written.
                await netStream.FlushAsync();
            }
        }

        private string GetOriginalFileName()
        {
            // Prefer the globally remembered original file, then the local file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback text if there is no original file.
            if (file == null)
                return "the uploaded image";

            // Return file name including extension.
            return file.Name;
        }

        private string GetSuggestedCopyName()
        {
            // Prefer the globally remembered original file, then the local file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback copy name.
            if (file == null)
                return "Edited image copy";

            // Use original file name without extension plus "copy".
            return Path.GetFileNameWithoutExtension(file.Name) + " copy";
        }

        private string GetDirectoryText(StorageFile file)
        {
            // If no path is available, use generic fallback text.
            if (file == null || string.IsNullOrWhiteSpace(file.Path))
                return "the selected folder";

            // Extract the folder path from the full file path.
            string directory = Path.GetDirectoryName(file.Path);

            // Fallback if directory could not be extracted.
            if (string.IsNullOrWhiteSpace(directory))
                return "the selected folder";

            // Return folder path.
            return directory;
        }

        private async void UploadFileButton_Click(object sender, RoutedEventArgs e)
        {
            // Create an image file picker.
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

            // Show picker and store selected file.
            originalFile = await picker.PickSingleFileAsync();

            // Stop if the user cancels.
            if (originalFile == null)
                return;

            // Store uploaded file globally so all pages can save back to it.
            ImageHistory.OriginalFile = originalFile;

            // Dispose previous images before loading a new one.
            image?.Dispose();
            temperatureBaseImage?.Dispose();

            // Load selected file into ImageSharp.
            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            // Store a base copy for temperature preview calculations.
            temperatureBaseImage = image.Clone();

            // Reset slider to neutral temperature.
            AdjustTemperatureSlider.Value = 127;

            // Add uploaded image to global history.
            await ImageHistory.AddAsync(image);

            // Update visible preview.
            await UpdatePreviewAsync();
        }

        private async void AdjustTemperatureSlider_ManipulationCompleted(
            object sender,
            ManipulationCompletedRoutedEventArgs e)
        {
            // Commit the slider change only when the user stops dragging.
            await CommitTemperatureChangeAsync();
        }

        private async Task CommitTemperatureChangeAsync()
        {
            // Do nothing if no image/base image exists.
            if (image == null || temperatureBaseImage == null)
                return;

            // Make the current adjusted image the new base image.
            temperatureBaseImage.Dispose();
            temperatureBaseImage = image.Clone();

            // Save the committed temperature change to global history.
            await ImageHistory.AddAsync(image);
        }

        private async Task LoadImageFromBytesAsync(byte[] bytes)
        {
            // Stop if no bytes were supplied.
            if (bytes == null)
                return;

            // Dispose previous images before replacing them.
            image?.Dispose();
            temperatureBaseImage?.Dispose();

            // Convert history bytes back into an ImageSharp image.
            image = await ImageHistory.CreateImageSharpImageAsync(bytes);

            // Store a base copy for temperature previews.
            temperatureBaseImage = image.Clone();

            // Reset slider to neutral whenever a history image is loaded.
            AdjustTemperatureSlider.Value = 127;

            // Update preview with loaded image.
            await UpdatePreviewAsync();
        }

        private async Task UpdatePreviewAsync()
        {
            // Stop if no image is loaded.
            if (image == null)
                return;

            // Encode the current ImageSharp image as PNG in memory.
            using (var memoryStream = new MemoryStream())
            {
                await image.SaveAsync(memoryStream, new PngEncoder());
                memoryStream.Position = 0;

                // Create a UWP BitmapImage for display.
                var bitmap = new BitmapImage();

                // Copy the PNG bytes into a UWP random access stream.
                using (var ras = new InMemoryRandomAccessStream())
                {
                    await ras.WriteAsync(memoryStream.ToArray().AsBuffer());
                    ras.Seek(0);

                    // Load the bitmap from the stream.
                    await bitmap.SetSourceAsync(ras);
                }

                // Show bitmap in the preview image control.
                PreviewImage.Source = bitmap;
            }
        }

        private async void AdjustTemperatureSlider_ValueChanged(
            object sender,
            Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            // Do nothing until an image has been loaded and a base image exists.
            if (temperatureBaseImage == null)
                return;

            // Rebuild the preview from the base image every time.
            // This prevents temperature from stacking repeatedly during slider movement.
            image?.Dispose();
            image = temperatureBaseImage.Clone();

            // Convert slider value into a temperature amount from negative/cool to positive/warm.
            float sliderValue = (float)e.NewValue;
            float temperatureAmount = (sliderValue - 127f) / 128f;

            // Apply temperature preview to the cloned image.
            ApplyTemperature(image, temperatureAmount);

            // Refresh preview so the user sees the slider effect.
            await UpdatePreviewAsync();
        }

        private static void ApplyTemperature(ImageSharpImage targetImage, float amount)
        {
            // Loop through every pixel in the image.
            for (int y = 0; y < targetImage.Height; y++)
            {
                for (int x = 0; x < targetImage.Width; x++)
                {
                    // Read the current pixel.
                    Rgba32 pixel = targetImage[x, y];

                    // Positive amount warms the image by increasing red and reducing blue.
                    if (amount > 0)
                    {
                        pixel.R = ClampToByte(pixel.R + (amount * 40f));
                        pixel.B = ClampToByte(pixel.B - (amount * 30f));
                    }
                    // Negative amount cools the image by reducing red and increasing blue.
                    else if (amount < 0)
                    {
                        float coolAmount = -amount;

                        pixel.R = ClampToByte(pixel.R - (coolAmount * 30f));
                        pixel.B = ClampToByte(pixel.B + (coolAmount * 40f));
                    }

                    // Write the adjusted pixel back into the image.
                    targetImage[x, y] = pixel;
                }
            }
        }

        private static byte ClampToByte(float value)
        {
            // Prevent values below the valid byte range.
            if (value < 0)
                return 0;

            // Prevent values above the valid byte range.
            if (value > 255)
                return 255;

            // Convert valid value to byte.
            return (byte)value;
        }
    }
}