using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Gaming.Input;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace PhotoEditor
{
    public sealed partial class ToolsPage : Page
    {
        public ToolsPage()
        {
            this.InitializeComponent();
        }

        private void RotateButton_Copy_Click(object sender, RoutedEventArgs e)
        {

        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(StartPage));
        }

        private void RotateButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(RotatePage));
        }

        private void MirrorHButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(MirrorHPage));
        }

        private void MirrorVButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(MirrorVPage));
        }

        private void CropButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(CropImagePage));
        }

        private void BrightnessButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(AdjustBrightnessPage));
        }

        private void ContrastButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(AdjustContrastPage));
        }

        private void TintButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(AdjustTintPage));
        }

        private void TemperatureButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(AdjustTemperaturePage));
        }

        private void HistoryButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(HistoryPage));
        }
    }
}