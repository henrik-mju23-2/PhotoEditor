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
    public sealed partial class AdjustTintPage : Page
    {
        private StorageFile originalFile;
        private ImageSharpImage image;
        private ImageSharpImage tintBaseImage;

        private readonly Stack<ImageSharpImage> undoStack = new Stack<ImageSharpImage>();
        private readonly Stack<ImageSharpImage> redoStack = new Stack<ImageSharpImage>();

        public AdjustTintPage()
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

            tintBaseImage?.Dispose();
            tintBaseImage = image.Clone();

            await UpdatePreviewAsync();
        }

        private async void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            if (redoStack.Count == 0 || image == null)
                return;

            undoStack.Push(image.Clone());

            image.Dispose();
            image = redoStack.Pop();

            tintBaseImage?.Dispose();
            tintBaseImage = image.Clone();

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

            tintBaseImage?.Dispose();
            tintBaseImage = image.Clone();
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
            tintBaseImage?.Dispose();

            ClearImageStack(undoStack);
            ClearImageStack(redoStack);

            using (IRandomAccessStream fileStream =
                   await originalFile.OpenAsync(FileAccessMode.Read))
            using (Stream netStream = fileStream.AsStreamForRead())
            {
                image = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(netStream);
            }

            tintBaseImage = image.Clone();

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

        private async void AdjustTintSlider_ValueChanged(
            object sender,
            Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (tintBaseImage == null)
                return;

            image?.Dispose();
            image = tintBaseImage.Clone();

            float sliderValue = (float)e.NewValue;

            float hueDegrees = ((sliderValue - 127f) / 127f) * 180f;

            image.Mutate(x => x.Hue(hueDegrees));

            await UpdatePreviewAsync();
        }
    }
}