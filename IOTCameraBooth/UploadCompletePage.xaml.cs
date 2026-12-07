using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;
using Windows.Storage.Streams;
using ZXing.Net.Mobile;
using ZXing.Mobile;
using ZXing.QrCode;
// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace IOTCameraBooth
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class UploadCompletePage : Page
    {
        private DispatcherTimer autoReturnTimer;
        public UploadCompletePage()
        {
            this.InitializeComponent();
            StartTimer();
            GetUploadedImage();
        }
        private void StartTimer()
        {
            autoReturnTimer = new DispatcherTimer();
            // Cambia el número de segundos según lo que necesites (ej. 10 segundos)
            autoReturnTimer.Interval = TimeSpan.FromSeconds(5);
            autoReturnTimer.Tick += AutoReturnTimer_Tick;
            autoReturnTimer.Start();
        }

        private void AutoReturnTimer_Tick(object sender, object e)
        {
            VolverAlInicio();
        }

        // Método centralizado para limpiar variables, detener el timer y regresar
        private void VolverAlInicio()
        {
            if (autoReturnTimer != null)
            {
                autoReturnTimer.Stop();
                autoReturnTimer.Tick -= AutoReturnTimer_Tick;
            }

            MainPage.globalObject.SetCurrentFile(null);
            MainPage.globalObject.SetDownloadURL(null);
            this.Frame.Navigate(typeof(StartScreen));
        }

        // Asegurarnos de detener el timer si se sale de la página por otro medio
        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            if (autoReturnTimer != null)
            {
                autoReturnTimer.Stop();
            }
        }
        public async void GetUploadedImage()
        {
            StorageFile file = await EditPage.editsFolder.GetFileAsync(MainPage.globalObject.GetCurrentFile());
            imgUploadedPhoto.Source = new BitmapImage(new Uri(file.Path));

            string urlParaQr = "https://photos.app.goo.gl/RfqBxzHcgrSN5SqL7";
            if (!string.IsNullOrEmpty(urlParaQr))
            {
                var write = new BarcodeWriter
                {
                    Format = ZXing.BarcodeFormat.QR_CODE,
                    Options = new QrCodeEncodingOptions
                    {
                        Width = 400,
                        Height = 400
                    }
                };
                imgQRCode.Source = write.Write(urlParaQr);
            }
        }

        private void DoneBtn_Click(object sender, RoutedEventArgs e)
        {
            MainPage.globalObject.SetCurrentFile(null);
            MainPage.globalObject.SetDownloadURL(null);
            this.Frame.Navigate(typeof(StartScreen));            
        }
    }
}
