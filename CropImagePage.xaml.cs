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
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public sealed partial class CropImagePage : Page
    {
        // Stores the image file selected from this page.
        private StorageFile originalFile;

        // Stores the currently edited ImageSharp image.
        private ImageSharpImage image;

        // Stores the temporary PNG file used by the Windows share UI.
        private StorageFile imageFileToShare;

        // These are kept for compatibility with earlier code.
        // Current Undo/Redo uses ImageHistory instead.
        private readonly Stack<ImageSharpImage> undoStack = new Stack<ImageSharpImage>();
        private readonly Stack<ImageSharpImage> redoStack = new Stack<ImageSharpImage>();

        // True while the user is dragging the crop box around.
        private bool isDraggingCropBox;

        // True while the user is resizing the crop box from one of its corners.
        private bool isResizingCropBox;

        // Tracks which corner handle is currently being resized.
        private ResizeHandle activeResizeHandle = ResizeHandle.None;

        // Stores the pointer position when a drag/resize begins.
        private Windows.Foundation.Point pointerStart;

        // Stores the crop box position and size when a drag/resize begins.
        private double cropBoxStartLeft;
        private double cropBoxStartTop;
        private double cropBoxStartWidth;
        private double cropBoxStartHeight;

        // Prevents the crop box from becoming too small.
        private const double MinimumCropSize = 40;

        // Identifies the resize handles on the crop box.
        private enum ResizeHandle
        {
            None,
            TopLeft,
            TopRight,
            BottomLeft,
            BottomRight
        }

        public CropImagePage()
        {
            this.InitializeComponent();

            // Sets the preferred window size.
            ApplicationView.PreferredLaunchViewSize =
                new Windows.Foundation.Size(1280, 720);

            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;

            // Hide crop UI until an image is loaded.
            CropBox.Visibility = Visibility.Collapsed;
            SetOverlayVisibility(Visibility.Collapsed);

            // Updates clipping and crop canvas size when the preview container changes size.
            ImageContainer.SizeChanged += ImageContainer_SizeChanged;

            // Pointer events for moving the crop box.
            CropBox.PointerPressed += CropBox_PointerPressed;
            CropBox.PointerMoved += CropBox_PointerMoved;
            CropBox.PointerReleased += CropBox_PointerReleased;

            // Pointer events for starting resize operations.
            TopLeftResizeHandle.PointerPressed += TopLeftResizeHandle_PointerPressed;
            TopRightResizeHandle.PointerPressed += TopRightResizeHandle_PointerPressed;
            BottomLeftResizeHandle.PointerPressed += BottomLeftResizeHandle_PointerPressed;
            BottomRightResizeHandle.PointerPressed += BottomRightResizeHandle_PointerPressed;

            // Pointer events for resizing while dragging a handle.
            TopLeftResizeHandle.PointerMoved += ResizeHandle_PointerMoved;
            TopRightResizeHandle.PointerMoved += ResizeHandle_PointerMoved;
            BottomLeftResizeHandle.PointerMoved += ResizeHandle_PointerMoved;
            BottomRightResizeHandle.PointerMoved += ResizeHandle_PointerMoved;

            // Pointer events for ending resize operations.
            TopLeftResizeHandle.PointerReleased += ResizeHandle_PointerReleased;
            TopRightResizeHandle.PointerReleased += ResizeHandle_PointerReleased;
            BottomLeftResizeHandle.PointerReleased += ResizeHandle_PointerReleased;
            BottomRightResizeHandle.PointerReleased += ResizeHandle_PointerReleased;

            // Hide save/export popups when the page is created.
            SaveBlurRectangle.Visibility = Visibility.Collapsed;
            SaveStatusText.Visibility = Visibility.Collapsed;
            ExportBlurRectangle.Visibility = Visibility.Collapsed;
            ExportStatusText.Visibility = Visibility.Collapsed;

            // Register this page for Windows share requests.
            DataTransferManager.GetForCurrentView().DataRequested += CropImagePage_DataRequested;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Get the globally stored original file so saving works across pages.
            originalFile = ImageHistory.OriginalFile;

            // If there is no selected image, there is nothing to load.
            if (ImageHistory.SelectedImageBytes == null)
                return;

            // Clear older local undo/redo data.
            ClearImageStack(undoStack);
            ClearImageStack(redoStack);

            // Load the current image from global history.
            await LoadImageFromBytesAsync(ImageHistory.SelectedImageBytes);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            // Unregister share event to avoid duplicate handlers when reopening the page.
            DataTransferManager.GetForCurrentView().DataRequested -= CropImagePage_DataRequested;

            base.OnNavigatedFrom(e);
        }

        private void ImageContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // The handles stick slightly outside the crop box, so the clip allows a small padding.
            double handlePadding = 12;

            // Clip preview content to the preview container while still allowing handle padding.
            ImageContainer.Clip = new RectangleGeometry
            {
                Rect = new Windows.Foundation.Rect(
                    -handlePadding,
                    -handlePadding,
                    ImageContainer.ActualWidth + handlePadding * 2,
                    ImageContainer.ActualHeight + handlePadding * 2)
            };

            // Keep the crop canvas exactly aligned with the preview container.
            CropCanvas.Width = ImageContainer.ActualWidth;
            CropCanvas.Height = ImageContainer.ActualHeight;

            // If an image is loaded, realign the crop box to the displayed image.
            if (image != null)
            {
                ResetCropBox();
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            // Return to ToolsPage.
            Frame.Navigate(typeof(ToolsPage));
        }

        private async void CropImageButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Get the visible image rectangle inside the preview container.
            var displayed = GetDisplayedImageInfo();

            if (displayed.Width <= 0 || displayed.Height <= 0)
                return;

            // Read the crop box coordinates from the canvas.
            double cropLeft = Canvas.GetLeft(CropBox);
            double cropTop = Canvas.GetTop(CropBox);
            double cropRight = cropLeft + CropBox.Width;
            double cropBottom = cropTop + CropBox.Height;

            // Get the displayed image bounds.
            double imageAreaLeft = displayed.Left;
            double imageAreaTop = displayed.Top;
            double imageAreaRight = displayed.Left + displayed.Width;
            double imageAreaBottom = displayed.Top + displayed.Height;

            // Clip the crop box to the actual displayed image area.
            double clippedLeft = Math.Max(cropLeft, imageAreaLeft);
            double clippedTop = Math.Max(cropTop, imageAreaTop);
            double clippedRight = Math.Min(cropRight, imageAreaRight);
            double clippedBottom = Math.Min(cropBottom, imageAreaBottom);

            // Stop if the crop rectangle is invalid.
            if (clippedRight <= clippedLeft || clippedBottom <= clippedTop)
                return;

            // Convert displayed-image coordinates into real image pixel coordinates.
            int cropX = (int)((clippedLeft - imageAreaLeft) * image.Width / displayed.Width);
            int cropY = (int)((clippedTop - imageAreaTop) * image.Height / displayed.Height);
            int cropWidth = (int)((clippedRight - clippedLeft) * image.Width / displayed.Width);
            int cropHeight = (int)((clippedBottom - clippedTop) * image.Height / displayed.Height);

            // Clamp crop start position so it cannot go outside the image.
            cropX = Math.Max(0, cropX);
            cropY = Math.Max(0, cropY);

            // Clamp crop size so it cannot extend past the image.
            cropWidth = Math.Min(cropWidth, image.Width - cropX);
            cropHeight = Math.Min(cropHeight, image.Height - cropY);

            // Stop if the crop dimensions are invalid.
            if (cropWidth <= 0 || cropHeight <= 0)
                return;

            // Crop the actual ImageSharp image.
            image.Mutate(i => i.Crop(
                new SixLabors.ImageSharp.Rectangle(
                    cropX,
                    cropY,
                    cropWidth,
                    cropHeight)));

            // Add the cropped image to the global history.
            await ImageHistory.AddAsync(image);

            // Refresh preview and reset crop box over the newly cropped image.
            await UpdatePreviewAsync();
            await Task.Delay(50);
            ResetCropBox();
        }

        private async void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            // Move one slot backward in global image history.
            byte[] bytes = ImageHistory.Undo();

            if (bytes == null)
                return;

            // Load the undo result.
            await LoadImageFromBytesAsync(bytes);
        }

        private async void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            // Move one slot forward in global image history.
            byte[] bytes = ImageHistory.Redo();

            if (bytes == null)
                return;

            // Load the redo result.
            await LoadImageFromBytesAsync(bytes);
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            // Tell HistoryPage to return to CropImagePage after selection.
            ImageHistory.ReturnPageType = typeof(CropImagePage);

            Frame.Navigate(typeof(HistoryPage));
        }

        private void SaveFileButton_Click(object sender, RoutedEventArgs e)
        {
            // Do nothing if no image is loaded.
            if (image == null)
                return;

            // Clear previous status message.
            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;

            // Open save popup.
            SaveBlurRectangle.Visibility = Visibility.Visible;
            SavePopUp.IsOpen = true;
        }

        private void SaveNoButton_Click(object sender, RoutedEventArgs e)
        {
            // Close save popup without saving.
            CloseSavePopup();
        }

        private async void SaveYesButton_Click(object sender, RoutedEventArgs e)
        {
            // Use global original file first, then local original file.
            StorageFile fileToSave = ImageHistory.OriginalFile ?? originalFile;

            if (image == null || fileToSave == null)
                return;

            // Overwrite the original file.
            await SaveImageToFileAsync(fileToSave);

            // Show confirmation message.
            SaveStatusText.Text =
                "Saved changes to " + fileToSave.Name + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private async void SaveAsCopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Open a save picker for saving a PNG copy.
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

            // Save the current image to the selected copy file.
            await SaveImageToFileAsync(copyFile);

            // Show confirmation message.
            SaveStatusText.Text =
                "Saved changes " + GetOriginalFileName() +
                " as a copy named " + copyFile.Name +
                " to " + GetDirectoryText(copyFile) + ".";

            SaveStatusText.Visibility = Visibility.Visible;
        }

        private void SaveDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Close save popup using the X/back button.
            CloseSavePopup();
        }

        private void CloseSavePopup()
        {
            // Hide popup and blur overlay.
            SavePopUp.IsOpen = false;
            SaveBlurRectangle.Visibility = Visibility.Collapsed;

            // Reset popup status text so it is hidden next time.
            SaveStatusText.Text = "";
            SaveStatusText.Visibility = Visibility.Collapsed;
        }

        private void LinkExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null)
                return;

            // Pre-fill export name with the original file name without extension.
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
            if (image == null)
                return;

            // Create temporary PNG file for Windows sharing.
            imageFileToShare =
                await ApplicationData.Current.TemporaryFolder.CreateFileAsync(
                    GetExportBaseName() + "_shared.png",
                    CreationCollisionOption.ReplaceExisting);

            // Save current image into the temporary share file.
            await SaveImageToFileAsync(imageFileToShare);

            // Open Windows share UI.
            DataTransferManager.ShowShareUI();
        }

        private void CropImagePage_DataRequested(
            DataTransferManager sender,
            DataRequestedEventArgs args)
        {
            // This method is called by Windows when the share UI needs data.
            DataRequest request = args.Request;

            // Set share title and description.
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
            if (image == null)
                return;

            // Get selected format info.
            string selectedExtension = GetSelectedExportExtension();
            string selectedFormatName = GetSelectedExportFormatName();

            // Read user-entered file name.
            string fileName = ExportFileNameTextBox.Text.Trim();

            // Use default name if the box is empty.
            if (string.IsNullOrWhiteSpace(fileName))
                fileName = GetExportBaseName();

            // Remove extension if the user typed one.
            fileName = Path.GetFileNameWithoutExtension(fileName);

            // Open file save picker for the selected format.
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

            // Save image using the chosen export encoder.
            await ExportImageToFileAsync(exportFile, selectedExtension);

            // Show export confirmation text.
            ExportStatusText.Text =
                "Saved " + exportFile.Name +
                " to " + GetDirectoryText(exportFile) + ".";

            ExportStatusText.Visibility = Visibility.Visible;
        }

        private void ExportDialogBackButton_Click(object sender, RoutedEventArgs e)
        {
            // Close export popup using the X/back button.
            CloseExportPopup();
        }

        private void CloseExportPopup()
        {
            // Hide popup and blur overlay.
            ExportPopUp.IsOpen = false;
            ExportBlurRectangle.Visibility = Visibility.Collapsed;

            // Reset popup status text.
            ExportStatusText.Text = "";
            ExportStatusText.Visibility = Visibility.Collapsed;
        }

        private string GetSelectedExportExtension()
        {
            // Read selected ComboBox item.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            // Fallback to PNG if nothing is selected.
            if (selectedItem == null || selectedItem.Tag == null)
                return ".png";

            // The Tag stores the file extension.
            return selectedItem.Tag.ToString();
        }

        private string GetSelectedExportFormatName()
        {
            // Read selected ComboBox item.
            ComboBoxItem selectedItem = ExportFormatComboBox.SelectedItem as ComboBoxItem;

            // Fallback to PNG if nothing is selected.
            if (selectedItem == null || selectedItem.Content == null)
                return "PNG";

            // The Content stores the visible format name.
            return selectedItem.Content.ToString();
        }

        private string GetExportBaseName()
        {
            // Prefer global original file, then local original file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback if no original file exists.
            if (file == null)
                return "Exported image";

            // Return file name without extension.
            return Path.GetFileNameWithoutExtension(file.Name);
        }

        private async Task ExportImageToFileAsync(StorageFile file, string extension)
        {
            // Open selected export file for writing.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                // Clear existing file contents.
                netStream.SetLength(0);

                // Normalize extension for comparison.
                extension = extension.ToLower();

                // Choose encoder based on selected format.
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

                // Make sure all data is written.
                await netStream.FlushAsync();
            }
        }

        private async Task SaveImageToFileAsync(StorageFile file)
        {
            // Open target file for writing.
            using (IRandomAccessStream fileStream =
                   await file.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                // Clear previous file contents.
                netStream.SetLength(0);

                // Save normal Save/Save as copy/share output as PNG.
                await image.SaveAsync(netStream, new PngEncoder());

                // Make sure all bytes are written.
                await netStream.FlushAsync();
            }
        }

        private string GetOriginalFileName()
        {
            // Prefer global original file, then local original file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback text if no file exists.
            if (file == null)
                return "the uploaded image";

            // Return file name including extension.
            return file.Name;
        }

        private string GetSuggestedCopyName()
        {
            // Prefer global original file, then local original file.
            StorageFile file = ImageHistory.OriginalFile ?? originalFile;

            // Fallback suggested copy name.
            if (file == null)
                return "Edited image copy";

            // Use original name without extension plus "copy".
            return Path.GetFileNameWithoutExtension(file.Name) + " copy";
        }

        private string GetDirectoryText(StorageFile file)
        {
            // If no path is available, use generic fallback text.
            if (file == null || string.IsNullOrWhiteSpace(file.Path))
                return "the selected folder";

            // Extract directory path from full file path.
            string directory = Path.GetDirectoryName(file.Path);

            // Fallback if directory could not be found.
            if (string.IsNullOrWhiteSpace(directory))
                return "the selected folder";

            // Return the folder path.
            return directory;
        }

        private async void UploadFileButton_Click(object sender, RoutedEventArgs e)
        {
            // Create image file picker.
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

            // Stop if user cancels.
            if (originalFile == null)
                return;

            // Store original file globally so all pages can save back to it.
            ImageHistory.OriginalFile = originalFile;

            // Dispose old image before loading new one.
            image?.Dispose();

            // Clear older local stacks.
            ClearImageStack(undoStack);
            ClearImageStack(redoStack);

            // Load selected file into ImageSharp.
            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            // Add uploaded image to global history.
            await ImageHistory.AddAsync(image);

            // Update preview and crop box.
            await UpdatePreviewAsync();
            await Task.Delay(50);
            ResetCropBox();
        }

        private async Task LoadImageFromBytesAsync(byte[] bytes)
        {
            // Stop if no bytes are provided.
            if (bytes == null)
                return;

            // Dispose previous image before replacing it.
            image?.Dispose();

            // Convert history bytes back into an ImageSharp image.
            image = await ImageHistory.CreateImageSharpImageAsync(bytes);

            // Update preview and crop box after image load.
            await UpdatePreviewAsync();
            await Task.Delay(50);
            ResetCropBox();
        }

        private async Task UpdatePreviewAsync()
        {
            // Stop if no image is loaded.
            if (image == null)
                return;

            // Save ImageSharp image into a memory stream as PNG.
            using (var memoryStream = new MemoryStream())
            {
                await image.SaveAsync(memoryStream, new PngEncoder());
                memoryStream.Position = 0;

                // Create UWP BitmapImage for preview display.
                var bitmap = new BitmapImage();

                // Copy the memory stream into a UWP random access stream.
                using (var ras = new InMemoryRandomAccessStream())
                {
                    await ras.WriteAsync(memoryStream.ToArray().AsBuffer());
                    ras.Seek(0);

                    // Load bitmap from the stream.
                    await bitmap.SetSourceAsync(ras);
                }

                // Show bitmap in the XAML Image control.
                PreviewImage.Source = bitmap;
            }
        }

        private void CropBox_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Do not drag if there is no image or a resize is already active.
            if (image == null || isResizingCropBox)
                return;

            // Start crop box dragging.
            isDraggingCropBox = true;

            // Store pointer start location and crop box start position.
            pointerStart = e.GetCurrentPoint(CropCanvas).Position;
            cropBoxStartLeft = Canvas.GetLeft(CropBox);
            cropBoxStartTop = Canvas.GetTop(CropBox);

            // Capture pointer so drag continues even if pointer leaves the crop box.
            CropBox.CapturePointer(e.Pointer);
        }

        private void CropBox_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            // Only move crop box while dragging.
            if (!isDraggingCropBox || image == null)
                return;

            // Get current pointer position.
            var current = e.GetCurrentPoint(CropCanvas).Position;

            // Calculate movement distance.
            double dx = current.X - pointerStart.X;
            double dy = current.Y - pointerStart.Y;

            // Apply movement to original crop box position.
            double newLeft = cropBoxStartLeft + dx;
            double newTop = cropBoxStartTop + dy;

            // Get displayed image bounds so the crop box cannot leave the image.
            var displayed = GetDisplayedImageInfo();

            // Keep crop box inside displayed image.
            newLeft = Clamp(newLeft, displayed.Left, displayed.Left + displayed.Width - CropBox.Width);
            newTop = Clamp(newTop, displayed.Top, displayed.Top + displayed.Height - CropBox.Height);

            // Move crop box.
            Canvas.SetLeft(CropBox, newLeft);
            Canvas.SetTop(CropBox, newTop);

            // Update the dark outside-crop overlay.
            UpdateCropOverlay();
        }

        private void CropBox_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            // End crop box dragging.
            isDraggingCropBox = false;

            // Release captured pointer.
            CropBox.ReleasePointerCapture(e.Pointer);
        }

        private void TopLeftResizeHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Begin resizing from the top-left corner.
            StartResize(e, ResizeHandle.TopLeft);
        }

        private void TopRightResizeHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Begin resizing from the top-right corner.
            StartResize(e, ResizeHandle.TopRight);
        }

        private void BottomLeftResizeHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Begin resizing from the bottom-left corner.
            StartResize(e, ResizeHandle.BottomLeft);
        }

        private void BottomRightResizeHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Begin resizing from the bottom-right corner.
            StartResize(e, ResizeHandle.BottomRight);
        }

        private void StartResize(PointerRoutedEventArgs e, ResizeHandle handle)
        {
            // Do not resize without an image.
            if (image == null)
                return;

            // Enable resize mode and disable drag mode.
            isResizingCropBox = true;
            isDraggingCropBox = false;

            // Remember which handle is being used.
            activeResizeHandle = handle;

            // Store pointer start position.
            pointerStart = e.GetCurrentPoint(CropCanvas).Position;

            // Store crop box start position and size.
            cropBoxStartLeft = Canvas.GetLeft(CropBox);
            cropBoxStartTop = Canvas.GetTop(CropBox);
            cropBoxStartWidth = CropBox.Width;
            cropBoxStartHeight = CropBox.Height;

            // Capture pointer on the handle being dragged.
            ((UIElement)e.OriginalSource).CapturePointer(e.Pointer);

            // Prevent this event from also starting crop-box movement.
            e.Handled = true;
        }

        private void ResizeHandle_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            // Only resize while a resize operation is active.
            if (!isResizingCropBox || image == null)
                return;

            // Get current pointer position.
            var current = e.GetCurrentPoint(CropCanvas).Position;

            // Calculate pointer movement distance.
            double dx = current.X - pointerStart.X;
            double dy = current.Y - pointerStart.Y;

            // Start with original crop box values.
            double newLeft = cropBoxStartLeft;
            double newTop = cropBoxStartTop;
            double newWidth = cropBoxStartWidth;
            double newHeight = cropBoxStartHeight;

            // Apply resize math depending on which corner is dragged.
            switch (activeResizeHandle)
            {
                case ResizeHandle.TopLeft:
                    newLeft = cropBoxStartLeft + dx;
                    newTop = cropBoxStartTop + dy;
                    newWidth = cropBoxStartWidth - dx;
                    newHeight = cropBoxStartHeight - dy;
                    break;

                case ResizeHandle.TopRight:
                    newTop = cropBoxStartTop + dy;
                    newWidth = cropBoxStartWidth + dx;
                    newHeight = cropBoxStartHeight - dy;
                    break;

                case ResizeHandle.BottomLeft:
                    newLeft = cropBoxStartLeft + dx;
                    newWidth = cropBoxStartWidth - dx;
                    newHeight = cropBoxStartHeight + dy;
                    break;

                case ResizeHandle.BottomRight:
                    newWidth = cropBoxStartWidth + dx;
                    newHeight = cropBoxStartHeight + dy;
                    break;
            }

            // Get displayed image bounds.
            var displayed = GetDisplayedImageInfo();

            // Prevent left side from going beyond image left.
            if (newLeft < displayed.Left)
            {
                double difference = displayed.Left - newLeft;
                newLeft = displayed.Left;
                newWidth -= difference;
            }

            // Prevent top side from going beyond image top.
            if (newTop < displayed.Top)
            {
                double difference = displayed.Top - newTop;
                newTop = displayed.Top;
                newHeight -= difference;
            }

            // Prevent right side from going beyond image right.
            if (newLeft + newWidth > displayed.Left + displayed.Width)
            {
                newWidth = displayed.Left + displayed.Width - newLeft;
            }

            // Prevent bottom side from going beyond image bottom.
            if (newTop + newHeight > displayed.Top + displayed.Height)
            {
                newHeight = displayed.Top + displayed.Height - newTop;
            }

            // Enforce minimum width.
            if (newWidth < MinimumCropSize)
            {
                // If resizing from the left, move left edge to preserve the right edge.
                if (activeResizeHandle == ResizeHandle.TopLeft ||
                    activeResizeHandle == ResizeHandle.BottomLeft)
                {
                    newLeft = cropBoxStartLeft + cropBoxStartWidth - MinimumCropSize;
                }

                newWidth = MinimumCropSize;
            }

            // Enforce minimum height.
            if (newHeight < MinimumCropSize)
            {
                // If resizing from the top, move top edge to preserve the bottom edge.
                if (activeResizeHandle == ResizeHandle.TopLeft ||
                    activeResizeHandle == ResizeHandle.TopRight)
                {
                    newTop = cropBoxStartTop + cropBoxStartHeight - MinimumCropSize;
                }

                newHeight = MinimumCropSize;
            }

            // Apply new crop box position and size.
            Canvas.SetLeft(CropBox, newLeft);
            Canvas.SetTop(CropBox, newTop);
            CropBox.Width = newWidth;
            CropBox.Height = newHeight;

            // Refresh outside-crop overlay.
            UpdateCropOverlay();

            // Prevent event from bubbling into other pointer handlers.
            e.Handled = true;
        }

        private void ResizeHandle_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            // End resize operation.
            isResizingCropBox = false;

            // Clear active resize handle.
            activeResizeHandle = ResizeHandle.None;

            // Release captured pointer.
            ((UIElement)sender).ReleasePointerCapture(e.Pointer);

            // Prevent event bubbling.
            e.Handled = true;
        }

        private void ResetCropBox()
        {
            // If no image exists, hide crop UI.
            if (image == null)
            {
                CropBox.Visibility = Visibility.Collapsed;
                SetOverlayVisibility(Visibility.Collapsed);
                return;
            }

            // Get displayed image bounds.
            var displayed = GetDisplayedImageInfo();

            // If the image has not laid out yet, hide crop UI.
            if (displayed.Width <= 0 || displayed.Height <= 0)
            {
                CropBox.Visibility = Visibility.Collapsed;
                SetOverlayVisibility(Visibility.Collapsed);
                return;
            }

            // Show crop box.
            CropBox.Visibility = Visibility.Visible;

            // Make crop box cover the entire displayed image.
            CropBox.Width = displayed.Width;
            CropBox.Height = displayed.Height;

            // Position crop box over the displayed image.
            Canvas.SetLeft(CropBox, displayed.Left);
            Canvas.SetTop(CropBox, displayed.Top);

            // Update overlay around crop box.
            UpdateCropOverlay();
        }

        private void UpdateCropOverlay()
        {
            // Hide overlay if there is no image or crop box is hidden.
            if (image == null || CropBox.Visibility != Visibility.Visible)
            {
                SetOverlayVisibility(Visibility.Collapsed);
                return;
            }

            // Get displayed image bounds.
            var displayed = GetDisplayedImageInfo();

            // Hide overlay if displayed image bounds are invalid.
            if (displayed.Width <= 0 || displayed.Height <= 0)
            {
                SetOverlayVisibility(Visibility.Collapsed);
                return;
            }

            // Calculate displayed image edges.
            double imageLeft = displayed.Left;
            double imageTop = displayed.Top;
            double imageRight = displayed.Left + displayed.Width;
            double imageBottom = displayed.Top + displayed.Height;

            // Calculate crop box edges.
            double cropLeft = Canvas.GetLeft(CropBox);
            double cropTop = Canvas.GetTop(CropBox);
            double cropRight = cropLeft + CropBox.Width;
            double cropBottom = cropTop + CropBox.Height;

            // Clamp crop box edges to the image bounds.
            cropLeft = Clamp(cropLeft, imageLeft, imageRight);
            cropTop = Clamp(cropTop, imageTop, imageBottom);
            cropRight = Clamp(cropRight, imageLeft, imageRight);
            cropBottom = Clamp(cropBottom, imageTop, imageBottom);

            // Show overlay rectangles.
            SetOverlayVisibility(Visibility.Visible);

            // Top overlay covers the area above the crop box.
            Canvas.SetLeft(OverlayTop, imageLeft);
            Canvas.SetTop(OverlayTop, imageTop);
            OverlayTop.Width = displayed.Width;
            OverlayTop.Height = Math.Max(0, cropTop - imageTop);

            // Left overlay covers the area left of the crop box.
            Canvas.SetLeft(OverlayLeft, imageLeft);
            Canvas.SetTop(OverlayLeft, cropTop);
            OverlayLeft.Width = Math.Max(0, cropLeft - imageLeft);
            OverlayLeft.Height = Math.Max(0, cropBottom - cropTop);

            // Right overlay covers the area right of the crop box.
            Canvas.SetLeft(OverlayRight, cropRight);
            Canvas.SetTop(OverlayRight, cropTop);
            OverlayRight.Width = Math.Max(0, imageRight - cropRight);
            OverlayRight.Height = Math.Max(0, cropBottom - cropTop);

            // Bottom overlay covers the area below the crop box.
            Canvas.SetLeft(OverlayBottom, imageLeft);
            Canvas.SetTop(OverlayBottom, cropBottom);
            OverlayBottom.Width = displayed.Width;
            OverlayBottom.Height = Math.Max(0, imageBottom - cropBottom);
        }

        private void SetOverlayVisibility(Visibility visibility)
        {
            // Apply the same visibility to all four overlay rectangles.
            OverlayTop.Visibility = visibility;
            OverlayLeft.Visibility = visibility;
            OverlayRight.Visibility = visibility;
            OverlayBottom.Visibility = visibility;
        }

        private DisplayedImageInfo GetDisplayedImageInfo()
        {
            // If image/container is unavailable, return container dimensions as fallback.
            if (image == null || ImageContainer.ActualWidth <= 0 || ImageContainer.ActualHeight <= 0)
            {
                return new DisplayedImageInfo
                {
                    Left = 0,
                    Top = 0,
                    Width = ImageContainer.ActualWidth,
                    Height = ImageContainer.ActualHeight
                };
            }

            // Get preview container size.
            double containerWidth = ImageContainer.ActualWidth;
            double containerHeight = ImageContainer.ActualHeight;

            // Calculate aspect ratios.
            double imageAspect = (double)image.Width / image.Height;
            double containerAspect = containerWidth / containerHeight;

            double displayedWidth;
            double displayedHeight;
            double displayedLeft;
            double displayedTop;

            // If the image is wider than the container, width fills the container.
            if (imageAspect > containerAspect)
            {
                displayedWidth = containerWidth;
                displayedHeight = containerWidth / imageAspect;
                displayedLeft = 0;
                displayedTop = (containerHeight - displayedHeight) / 2;
            }
            // Otherwise, height fills the container.
            else
            {
                displayedHeight = containerHeight;
                displayedWidth = containerHeight * imageAspect;
                displayedTop = 0;
                displayedLeft = (containerWidth - displayedWidth) / 2;
            }

            // Return the actual visible image rectangle inside the container.
            return new DisplayedImageInfo
            {
                Left = displayedLeft,
                Top = displayedTop,
                Width = displayedWidth,
                Height = displayedHeight
            };
        }

        private static double Clamp(double value, double min, double max)
        {
            // If max is less than min, return min to avoid invalid range behavior.
            if (max < min)
                return min;

            // Clamp below minimum.
            if (value < min)
                return min;

            // Clamp above maximum.
            if (value > max)
                return max;

            // Value is already inside range.
            return value;
        }

        private static void ClearImageStack(Stack<ImageSharpImage> stack)
        {
            // Dispose all images in a stack to avoid memory leaks.
            while (stack.Count > 0)
            {
                stack.Pop().Dispose();
            }
        }

        private struct DisplayedImageInfo
        {
            // Left position of displayed image inside ImageContainer.
            public double Left;

            // Top position of displayed image inside ImageContainer.
            public double Top;

            // Displayed image width inside ImageContainer.
            public double Width;

            // Displayed image height inside ImageContainer.
            public double Height;
        }
    }
}