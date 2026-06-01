using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Windows.Storage.Streams;
using Windows.UI.Xaml.Media.Imaging;
using Windows.Storage;

using ImageSharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace PhotoEditor
{
    public static class ImageHistory
    {
        // Maximum number of history images the app stores.
        private const int MaxSlots = 8;

        // Stores each history image as PNG bytes.
        private static readonly List<byte[]> slots = new List<byte[]>();

        // Points to the next history slot that will be written.
        // When this reaches 8, it wraps back to 0.
        private static int nextSlotIndex = 0;

        // The image currently selected for editing/display.
        public static byte[] SelectedImageBytes { get; private set; }

        // The newest image added to history.
        public static byte[] LatestImageBytes { get; private set; }

        // Stores which page opened HistoryPage.
        public static Type ReturnPageType { get; set; }

        // Stores the original uploaded file so Save can overwrite it from any page.
        public static StorageFile OriginalFile { get; set; }

        // Returns how many history slots are currently filled.
        public static int Count => slots.Count;

        public static async Task AddAsync(ImageSharpImage image)
        {
            // Convert the ImageSharp image into PNG bytes for storage.
            using (var stream = new MemoryStream())
            {
                await image.SaveAsync(stream, new PngEncoder());

                byte[] bytes = stream.ToArray();

                // The added image becomes both the latest image and selected image.
                LatestImageBytes = bytes;
                SelectedImageBytes = bytes;

                // Fill empty slots first.
                if (slots.Count < MaxSlots)
                {
                    slots.Add(bytes);
                }
                // Once all 8 slots are full, overwrite the oldest slot.
                else
                {
                    slots[nextSlotIndex] = bytes;
                }

                // Move to the next slot, wrapping from slot 8 back to slot 1.
                nextSlotIndex = (nextSlotIndex + 1) % MaxSlots;
            }
        }

        public static byte[] GetBytes(int index)
        {
            // Return null if the requested slot does not exist.
            if (index < 0 || index >= slots.Count)
                return null;

            // Return the image bytes stored in the requested slot.
            return slots[index];
        }

        public static void Select(int index)
        {
            // Set the selected image to the clicked history slot.
            SelectedImageBytes = GetBytes(index);
        }

        public static void SelectLatest()
        {
            // Restore selection to the newest edited/uploaded image.
            SelectedImageBytes = LatestImageBytes;
        }

        public static async Task<BitmapImage> CreateBitmapImageAsync(byte[] bytes)
        {
            // Return null if there is no image data.
            if (bytes == null)
                return null;

            // BitmapImage is used by XAML Image/ImageBrush controls.
            var bitmap = new BitmapImage();

            // Load the byte array into a UWP random access stream.
            using (var ras = new InMemoryRandomAccessStream())
            {
                await ras.WriteAsync(bytes.AsBuffer());
                ras.Seek(0);

                // Decode the stream into the BitmapImage.
                await bitmap.SetSourceAsync(ras);
            }

            return bitmap;
        }

        public static async Task<ImageSharpImage> CreateImageSharpImageAsync(byte[] bytes)
        {
            // Return null if there is no image data.
            if (bytes == null)
                return null;

            // Convert stored PNG bytes back into an editable ImageSharp image.
            using (var stream = new MemoryStream(bytes))
            {
                return await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(stream);
            }
        }

        public static byte[] Undo()
        {
            // No history means there is nothing to undo.
            if (slots.Count == 0)
                return null;

            // Move one history slot backward.
            nextSlotIndex--;

            // Wrap from slot 1 back to the last filled slot.
            if (nextSlotIndex < 0)
                nextSlotIndex = slots.Count - 1;

            // Select the image in the new history position.
            SelectedImageBytes = slots[nextSlotIndex];

            // Keep LatestImageBytes synced with the currently selected undo image.
            LatestImageBytes = SelectedImageBytes;

            return SelectedImageBytes;
        }

        public static byte[] Redo()
        {
            // No history means there is nothing to redo.
            if (slots.Count == 0)
                return null;

            // Move one history slot forward.
            nextSlotIndex++;

            // Wrap from the last filled slot back to slot 1.
            if (nextSlotIndex >= slots.Count)
                nextSlotIndex = 0;

            // Select the image in the new history position.
            SelectedImageBytes = slots[nextSlotIndex];

            // Keep LatestImageBytes synced with the currently selected redo image.
            LatestImageBytes = SelectedImageBytes;

            return SelectedImageBytes;
        }
    }
}