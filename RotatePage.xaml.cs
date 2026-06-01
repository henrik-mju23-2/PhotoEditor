using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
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
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public sealed partial class RotatePage : Page
    {
        // Stores the file that was uploaded on this page.
        private StorageFile originalFile;

        // Stores the currently edited ImageSharp image.
        private ImageSharpImage image;

        // Stores the temporary image file used by the Windows share UI.
        private StorageFile imageFileToShare;

        public RotatePage()
        {
            this.InitializeComponent();

            // Sets the preferred app window size.
            ApplicationView.PreferredLaunchViewSize =
                new Windows.Foundation.Size(1280, 720);

            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;

            // Keeps the preview image clipped inside the preview container.
            ImageContainer.SizeChanged += ImageContainer_SizeChanged;

            // Hides the save popup overlay and status text when the page opens.
            SaveBlurRectangle.Visibility = Visibility.Collapsed;
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Hides the export/share popup overlay and status text when the page opens.
            ExportBlurRectangle.Visibility = Visibility.Collapsed;
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Registers the page for Windows share requests.
            DataTransferManager.GetForCurrentView().DataRequested += RotatePage_DataRequested;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Gets the globally remembered original file so saving works across pages.
            originalFile = ImageHistory.OriginalFile;

            // If no image has been selected or uploaded yet, there is nothing to load.
            if (ImageHistory.SelectedImageBytes == null)
                return;

            // Loads the currently selected history image into this page.
            await LoadImageFromBytesAsync(ImageHistory.SelectedImageBytes);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            // Unregisters the share event to avoid duplicate handlers if the page is reopened.
            DataTransferManager.GetForCurrentView().DataRequested -= RotatePage_DataRequested;

            base.OnNavigatedFrom(e);
        }

        private void ImageContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Clips the image preview so it cannot draw outside ImageContainer.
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
            // Returns to the tools page.
            Frame.Navigate(typeof(ToolsPage));
        }

        private async void RotateButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Rotates the current image 270 degrees.
            image.Mutate(x => x.Rotate(RotateMode.Rotate270));

            // Saves the rotated image into the global history system.
            await ImageHistory.AddAsync(image);

            // Refreshes the visible preview.
            await UpdatePreviewAsync();
        }

        private async void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            // Moves one step backward in the global image history.
            byte[] bytes = ImageHistory.Undo();

            if (bytes == null)
                return;

            // Loads the undo result into this page.
            await LoadImageFromBytesAsync(bytes);
        }

        private async void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            // Moves one step forward in the global image history.
            byte[] bytes = ImageHistory.Redo();

            if (bytes == null)
                return;

            // Loads the redo result into this page.
            await LoadImageFromBytesAsync(bytes);
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            // Tells HistoryPage to return to RotatePage after a history image is selected.
            ImageHistory.ReturnPageType = typeof(RotatePage);

            Frame.Navigate(typeof(HistoryPage));
        }

        private void SaveFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Clears previous save messages.
            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Opens the save confirmation popup.
            SaveBlurRectangle.Visibility = Visibility.Visible;
            SavePopUp.IsOpen = true;
        }

        private void SaveNoButton_Click(object sender, RoutedEventArgs e)
        {
            // Closes the save popup without saving.
            CloseSavePopup();
        }

        private async void SaveYesButton_Click(object sender, RoutedEventArgs e)
        {
            // Uses the globally stored original file first, then falls back to this page's file.
            StorageFile fileToSave = ImageHistory.OriginalFile ?? originalFile;

            if (image == null || fileToSave == null)
                return;

            // Overwrites the original file.
            await SaveImageToFileAsync(fileToSave);

            // Shows confirmation text in the save popup.
            SaveStatusText.Text =
                "Saved changes to " + fileToSave.Name + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private async void SaveAsCopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Opens a save picker so the user can choose copy name and location.
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                SuggestedFileName = GetSuggestedCopyName()
            };

            picker.FileTypeChoices.Add(
                "PNG image",
                new List<string> { ".png" });

            StorageFile copyFile = await picker.PickSaveFileAsync();

            if (copyFile == null)
                return;

            // Saves the current image as a PNG copy.
            await SaveImageToFileAsync(copyFile);

            string originalName = GetOriginalFileName();
            string copyDirectory = GetDirectoryText(copyFile);

            // Shows confirmation text in the save popup.
            SaveStatusText.Text =
                "Saved changes " + originalName +
                " as a copy named " + copyFile.Name +
                " to " + copyDirectory + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private void SaveDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Closes the save popup and clears its message.
            CloseSavePopup();
        }

        private void CloseSavePopup()
        {
            SavePopUp.IsOpen = false;
            SaveBlurRectangle.Visibility = Visibility.Collapsed;

            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;
        }

        private void LinkExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Fills the export name box with the uploaded file name without extension.
            ExportFileNameTextBox.Text = GetExportBaseName();

            // Defaults the export format to PNG.
            ExportFormatComboBox.SelectedIndex = 0;

            // Clears previous export messages.
            ExportStatusText.Text = "";
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Opens the export/share popup.
            ExportBlurRectangle.Visibility = Visibility.Visible;
            ExportPopUp.IsOpen = true;
        }

        private async void ShareButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Saves the current image into a temporary PNG file for Windows sharing.
            imageFileToShare =
                await ApplicationData.Current.TemporaryFolder.CreateFileAsync(
                    GetExportBaseName() + "_shared.png",
                    CreationCollisionOption.ReplaceExisting);

            await SaveImageToFileAsync(imageFileToShare);

            // Opens the Windows share UI.
            DataTransferManager.ShowShareUI();
        }

        private void RotatePage_DataRequested(
            DataTransferManager sender,
            DataRequestedEventArgs args)
        {
            DataRequest request = args.Request;

            // Sets the share title and description shown in the Windows share UI.
            request.Data.Properties.Title = "Edited image";
            request.Data.Properties.Description = "Share the edited image.";

            // Adds the temporary PNG file to the share package.
            if (imageFileToShare != null)
            {
                request.Data.SetStorageItems(new[] { imageFileToShare });
            }
        }

        private async void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Gets the chosen export format from the ComboBox.
            string selectedExtension = GetSelectedExportExtension();
            string selectedFormatName = GetSelectedExportFormatName();

            // Gets the requested file name from the TextBox.
            string fileName = ExportFileNameTextBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(fileName))
                fileName = GetExportBaseName();

            // Removes any extension the user typed manually.
            fileName = Path.GetFileNameWithoutExtension(fileName);

            // Opens a save picker for the selected format.
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                SuggestedFileName = fileName
            };

            picker.FileTypeChoices.Add(
                selectedFormatName + " image",
                new List<string> { selectedExtension });

            StorageFile exportFile = await picker.PickSaveFileAsync();

            if (exportFile == null)
                return;

            // Saves the image using the encoder that matches the chosen extension.
            await ExportImageToFileAsync(exportFile, selectedExtension);

            // Shows confirmation text in the export popup.
            ExportStatusText.Text =
                "Saved " + exportFile.Name +
                " to " + GetDirectoryText(exportFile) + ".";

            ExportStatusText.Visibility = Visibility.Visible;
        }

        private void ExportDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Closes the export popup and clears its message.
            CloseExportPopup();
        }

        private void CloseExportPopup()
        {
            ExportPopUp.IsOpen = false;
            ExportBlurRectangle.Visibility = Visibility.Collapsed;

            ExportStatusText.Text = "";
            ExportStatusText.Visibility = Visibility.Collapsed;
        }

        private string GetSelectedExportExtension()
        {
            // Reads the selected export format extension from the ComboBoxItem Tag.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            if (selectedItem == null || selectedItem.Tag == null)
                return ".png";

            return selectedItem.Tag.ToString();
        }

        private string GetSelectedExportFormatName()
        {
            // Reads the visible selected export format name from the ComboBoxItem Content.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            if (selectedItem == null || selectedItem.Content == null)
                return "PNG";

            return selectedItem.Content.ToString();
        }

        private string GetExportBaseName()
        {
            // Uses the uploaded file name without its extension as the default export name.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            if (file == null)
                return "Exported image";

            return Path.GetFileNameWithoutExtension(file.Name);
        }

        private async Task ExportImageToFileAsync(StorageFile file, string extension)
        {
            // Opens the chosen export file for writing.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                netStream.SetLength(0);

                extension = extension.ToLower();

                // Chooses the ImageSharp encoder based on the selected extension.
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

                await netStream.FlushAsync();
            }
        }

        private async Task SaveImageToFileAsync(StorageFile file)
        {
            // Saves the current image as PNG to the provided file.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                netStream.SetLength(0);

                await image.SaveAsync(netStream, new PngEncoder());
                await netStream.FlushAsync();
            }
        }

        private string GetOriginalFileName()
        {
            // Returns the uploaded image's file name, or fallback text if none exists.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            if (file == null)
                return "the uploaded image";

            return file.Name;
        }

        private string GetSuggestedCopyName()
        {
            // Creates a default name for Save as copy.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            if (file == null)
                return "Edited image copy";

            string nameWithoutExtension = Path.GetFileNameWithoutExtension(file.Name);

            return nameWithoutExtension + " copy";
        }

        private string GetDirectoryText(StorageFile file)
        {
            // Returns a readable folder path for save/export confirmation text.
            if (file == null || string.IsNullOrWhiteSpace(file.Path))
                return "the selected folder";

            string directory = Path.GetDirectoryName(file.Path);

            if (string.IsNullOrWhiteSpace(directory))
                return "the selected folder";

            return directory;
        }

        private async void UploadFileButton_Click(object sender, RoutedEventArgs e)
        {
            // Opens the file picker so the user can select an image.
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

            originalFile = await picker.PickSingleFileAsync();

            if (originalFile == null)
                return;

            // Stores the uploaded file globally so all pages can save back to it.
            ImageHistory.OriginalFile = originalFile;

            image?.Dispose();

            // Loads the selected file into ImageSharp.
            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            // Adds the uploaded image to the shared history.
            await ImageHistory.AddAsync(image);

            // Updates the preview.
            await UpdatePreviewAsync();
        }

        private async Task LoadImageFromBytesAsync(byte[] bytes)
        {
            if (bytes == null)
                return;

            image?.Dispose();

            // Creates an ImageSharp image from stored history bytes.
            image = await ImageHistory.CreateImageSharpImageAsync(bytes);

            await UpdatePreviewAsync();
        }

        private async Task UpdatePreviewAsync()
        {
            if (image == null)
                return;

            // Converts the ImageSharp image to PNG bytes in memory.
            using (var memoryStream = new MemoryStream())
            {
                await image.SaveAsync(memoryStream, new PngEncoder());
                memoryStream.Position = 0;

                var bitmap = new BitmapImage();

                // Copies the PNG bytes into a UWP stream so BitmapImage can display it.
                using (var ras = new InMemoryRandomAccessStream())
                {
                    await ras.WriteAsync(memoryStream.ToArray().AsBuffer());
                    ras.Seek(0);

                    await bitmap.SetSourceAsync(ras);
                }

                // Displays the converted bitmap in the XAML Image control.
                PreviewImage.Source = bitmap;
            }
        }
    }
}