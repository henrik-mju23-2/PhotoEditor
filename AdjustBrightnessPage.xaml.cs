using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;
using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public sealed partial class AdjustBrightnessPage : Page
    {
        private StorageFile originalFile;
        private ImageSharpImage image;
        private ImageSharpImage brightnessBaseImage;

        private readonly Stack<ImageSharpImage> undoStack = new Stack<ImageSharpImage>();
        private readonly Stack<ImageSharpImage> redoStack = new Stack<ImageSharpImage>();

        public AdjustBrightnessPage()
        {
            this.InitializeComponent();

            ApplicationView.PreferredLaunchViewSize =
                new Windows.Foundation.Size(1280, 720);

            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(StartPage));
        }

        private async void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            if (undoStack.Count == 0 || image == null)
                return;

            redoStack.Push(image.Clone());

            image.Dispose();
            image = undoStack.Pop();

            await UpdatePreviewAsync();
        }

        private async void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            if (redoStack.Count == 0 || image == null)
                return;

            undoStack.Push(image.Clone());

            image.Dispose();
            image = redoStack.Pop();

            await UpdatePreviewAsync();
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private async void SaveFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (image == null || originalFile == null)
                return;

            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.ReadWrite))
            using (Stream netStream = fileStream.AsStreamForWrite())
            {
                netStream.SetLength(0);

                await image.SaveAsync(netStream, new PngEncoder());
                await netStream.FlushAsync();
            }
        }

        private async void UploadFileButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                ViewMode = PickerViewMode.Thumbnail
            };

            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".bmp");

            originalFile = await picker.PickSingleFileAsync();

            if (originalFile == null)
                return;

            image?.Dispose();

            ClearImageStack(undoStack);
            ClearImageStack(redoStack);

            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            brightnessBaseImage?.Dispose();
            brightnessBaseImage = image.Clone();

            await UpdatePreviewAsync();
        }

        private void LinkExportButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private async Task UpdatePreviewAsync()
        {
            if (image == null)
                return;

            using (var memoryStream = new MemoryStream())
            {
                await image.SaveAsync(memoryStream, new PngEncoder());
                memoryStream.Position = 0;

                var bitmap = new BitmapImage();

                using (var ras = new InMemoryRandomAccessStream())
                {
                    await ras.WriteAsync(memoryStream.ToArray().AsBuffer());
                    ras.Seek(0);

                    await bitmap.SetSourceAsync(ras);
                }

                PreviewImage.Source = bitmap;
            }
        }

        private static void ClearImageStack(Stack<ImageSharpImage> stack)
        {
            while (stack.Count > 0)
            {
                stack.Pop().Dispose();
            }
        }

        private async void AdjustBrightnessSlider_ValueChanged(object sender,Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (brightnessBaseImage == null)
                return;

            image?.Dispose();
            image = brightnessBaseImage.Clone();

            float sliderValue = (float)e.NewValue;

            float brightness;

            if (sliderValue == 127f)
            {
                brightness = 1.0f;
            }
            else if (sliderValue < 127f)
            {
                brightness = sliderValue / 127f;
            }
            else
            {
                brightness = 1.0f + ((sliderValue - 127f) / 128f);
            }

            image.Mutate(x => x.Brightness(brightness));

            await UpdatePreviewAsync();
        }
    }
}