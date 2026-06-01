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
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public sealed partial class ToolsPage : Page
    {
        // Stores the image file selected from this page.
        private StorageFile originalFile;

        // Stores the current editable ImageSharp image shown in the current-image preview.
        private ImageSharpImage image;

        // Stores the temporary PNG file that is passed to the Windows share UI.
        private StorageFile imageFileToShare;

        public ToolsPage()
        {
            this.InitializeComponent();

            // Keeps the current-image preview clipped inside its 250x250 container.
            ImageContainer.SizeChanged += ImageContainer_SizeChanged;

            // Hide save popup overlay and status text when the page is created.
            SaveBlurRectangle.Visibility = Visibility.Collapsed;
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Hide export/share popup overlay and status text when the page is created.
            ExportBlurRectangle.Visibility = Visibility.Collapsed;
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Register this page for Windows share requests.
            DataTransferManager.GetForCurrentView().DataRequested += ToolsPage_DataRequested;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Get the globally remembered original file so Save works across pages.
            originalFile = ImageHistory.OriginalFile;

            // If there is no selected image, there is nothing to display.
            if (ImageHistory.SelectedImageBytes == null)
                return;

            // Load the selected image into ToolsPage.
            await LoadImageFromBytesAsync(ImageHistory.SelectedImageBytes);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            // Unregister the share event so this page does not add duplicate handlers.
            DataTransferManager.GetForCurrentView().DataRequested -= ToolsPage_DataRequested;

            base.OnNavigatedFrom(e);
        }

        private void ImageContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Clip the current-image preview so it cannot draw outside the preview container.
            ImageContainer.Clip = new RectangleGeometry
            {
                Rect = new Windows.Foundation.Rect(
                    0,
                    0,
                    ImageContainer.ActualWidth,
                    ImageContainer.ActualHeight)
            };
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

        private void SaveButton_Click(object sender, RoutedEventArgs e)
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

            // Stop if the user cancels.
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
            // Hide popup and blur overlay.
            SavePopUp.IsOpen = false;
            SaveBlurRectangle.Visibility = Visibility.Collapsed;

            // Reset status text so it starts hidden next time.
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

        private void ToolsPage_DataRequested(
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

            // Get selected export format info.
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
                // Clear existing file contents.
                netStream.SetLength(0);

                // Normalize extension for comparison.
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
                // Clear existing file contents.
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

        private async void UploadButton_Click(object sender, RoutedEventArgs e)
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

            // Dispose previous image before loading a new one.
            image?.Dispose();

            // Load selected file into ImageSharp.
            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            // Add uploaded image to global history.
            await ImageHistory.AddAsync(image);

            // Update visible current-image preview.
            await UpdatePreviewAsync();
        }

        private async Task LoadImageFromBytesAsync(byte[] bytes)
        {
            // Stop if no bytes were supplied.
            if (bytes == null)
                return;

            // Dispose previous image before replacing it.
            image?.Dispose();

            // Convert history bytes back into an ImageSharp image.
            image = await ImageHistory.CreateImageSharpImageAsync(bytes);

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

                // Copy PNG bytes into a UWP random access stream.
                using (var ras = new InMemoryRandomAccessStream())
                {
                    await ras.WriteAsync(memoryStream.ToArray().AsBuffer());
                    ras.Seek(0);

                    // Load the bitmap from the stream.
                    await bitmap.SetSourceAsync(ras);
                }

                // Show bitmap in the ToolsPage current-image preview.
                Placeholder1.Source = bitmap;
            }
        }

        private void RotateButton_Copy_Click(object sender, RoutedEventArgs e)
        {
            // Currently unused duplicate rotate handler.
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            // Return to StartPage.
            Frame.Navigate(typeof(StartPage));
        }

        private void RotateButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to RotatePage.
            Frame.Navigate(typeof(RotatePage));
        }

        private void MirrorHButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to MirrorHPage.
            Frame.Navigate(typeof(MirrorHPage));
        }

        private void MirrorVButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to MirrorVPage.
            Frame.Navigate(typeof(MirrorVPage));
        }

        private void CropButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to CropImagePage.
            Frame.Navigate(typeof(CropImagePage));
        }

        private void BrightnessButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to AdjustBrightnessPage.
            Frame.Navigate(typeof(AdjustBrightnessPage));
        }

        private void ContrastButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to AdjustContrastPage.
            Frame.Navigate(typeof(AdjustContrastPage));
        }

        private void TintButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to AdjustTintPage.
            Frame.Navigate(typeof(AdjustTintPage));
        }

        private void TemperatureButton_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to AdjustTemperaturePage.
            Frame.Navigate(typeof(AdjustTemperaturePage));
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            // Tell HistoryPage to return to ToolsPage after a history image is chosen.
            ImageHistory.ReturnPageType = typeof(ToolsPage);

            Frame.Navigate(typeof(HistoryPage));
        }
    }
}