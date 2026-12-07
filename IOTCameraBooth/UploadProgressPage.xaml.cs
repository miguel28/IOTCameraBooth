using Google.Apis.Auth.OAuth2;
using Google.Apis.Util.Store;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace IOTCameraBooth
{
    public sealed partial class UploadProgressPage : Page
    {
        // Reemplaza con los datos de tu archivo client_secret_...json
        //private const string ClientId = "144079547022-tc95hvl9n7u850u69idj8sn58ee29vln.apps.googleusercontent.com";
        //private const string ClientSecret = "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";
        private const string AlbumTitle = "Boda Rubí y Miguel - Fotos";


        private static readonly HttpClient _http = new HttpClient();

        public UploadProgressPage()
        {
            this.InitializeComponent();
            GetUploadingImage();
        }

        public async void GetUploadingImage()
        {
            try
            {
                StorageFile file = await EditPage.editsFolder.GetFileAsync(MainPage.globalObject.GetCurrentFile());
                imgUploadingPhoto.Source = new BitmapImage(new Uri(file.Path));

                // 1. Respaldo local en Imágenes\PhotoBoot
                StorageFolder picturesFolder = KnownFolders.PicturesLibrary;
                StorageFolder photoBootFolder = await picturesFolder.CreateFolderAsync("PhotoBooth", CreationCollisionOption.OpenIfExists);

                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string newFileName = string.Format("Imagen_{0}{1}", timestamp, file.FileType);

                StorageFile savedFile = await file.CopyAsync(photoBootFolder, newFileName, NameCollisionOption.GenerateUniqueName);
                progressBar.Value = 20;

                // 2. Subir a Google Photos
                await UploadToGooglePhotosAsync(savedFile);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Error al procesar/subir foto: " + ex.Message);
                this.Frame.Navigate(typeof(UploadCompletePage));
            }
        }

        public async Task UploadToGooglePhotosAsync(StorageFile file)
        {
            // Paso 1: Obtener AccessToken válido
            string accessToken = await GetValidAccessTokenAsync();
            progressBar.Value = 40;

            // Paso 2: Obtener el ID del álbum o crearlo si es la primera vez
            string albumId = await GetOrCreateWeddingAlbumAsync(accessToken);
            progressBar.Value = 55;

            // Paso 3: Leer los bytes del StorageFile
            IBuffer buffer = await FileIO.ReadBufferAsync(file);
            byte[] imageBytes = buffer.ToArray();

            // Paso 4: Subir los bytes crudos para obtener el uploadToken
            string contentType = file.FileType.Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? "image/png"
                : "image/jpeg";

            string uploadToken;
            using (HttpRequestMessage uploadReq = new HttpRequestMessage(HttpMethod.Post, "https://photoslibrary.googleapis.com/v1/uploads"))
            {
                uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                uploadReq.Headers.Add("X-Goog-Upload-Content-Type", contentType);
                uploadReq.Headers.Add("X-Goog-Upload-Protocol", "raw");
                uploadReq.Content = new ByteArrayContent(imageBytes);
                uploadReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

                using (HttpResponseMessage uploadRes = await _http.SendAsync(uploadReq))
                {
                    uploadRes.EnsureSuccessStatusCode();
                    uploadToken = await uploadRes.Content.ReadAsStringAsync();
                }
            }
            progressBar.Value = 80;

            // Paso 5: Construir JSON con Newtonsoft.Json y asociar la foto al álbum
            var createPayload = new
            {
                albumId = albumId,
                newMediaItems = new[]
                {
                    new
                    {
                        description = "Cabina de fotos - IOTCameraBooth",
                        simpleMediaItem = new
                        {
                            fileName = file.Name,
                            uploadToken = uploadToken
                        }
                    }
                }
            };

            string jsonBody = JsonConvert.SerializeObject(createPayload);

            using (HttpRequestMessage createReq = new HttpRequestMessage(HttpMethod.Post, "https://photoslibrary.googleapis.com/v1/mediaItems:batchCreate"))
            {
                createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                createReq.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (HttpResponseMessage createRes = await _http.SendAsync(createReq))
                {
                    createRes.EnsureSuccessStatusCode();
                }
            }
            progressBar.Value = 100;

            await Task.Delay(TimeSpan.FromSeconds(0.5));
            this.Frame.Navigate(typeof(UploadCompletePage));
        }

        private const string ClientId = "144079547022-kn76buf1qtija8h5240oa1gksrdn16a3.apps.googleusercontent.com";
        private const string RedirectUri = "com.googleusercontent.apps.144079547022-kn76buf1qtija8h5240oa1gksrdn16a3:/oauth2redirect";

        private async Task<string> GetValidAccessTokenAsync()
        {
            ApplicationDataContainer localSettings = ApplicationData.Current.LocalSettings;


            // 1. Verificar AccessToken vigente
            object savedAccessToken;
            object savedExpiry;
            if (localSettings.Values.TryGetValue("GoogleAccessToken", out savedAccessToken) &&
                localSettings.Values.TryGetValue("GoogleTokenExpiry", out savedExpiry))
            {
                long expiryTicks = (long)savedExpiry;
                if (DateTime.UtcNow < new DateTime(expiryTicks).AddMinutes(-2))
                {
                    return (string)savedAccessToken;
                }
            }

            // 2. Renovar en segundo plano con RefreshToken si expiró la hora
            object savedRefreshToken;
            if (localSettings.Values.TryGetValue("GoogleRefreshToken", out savedRefreshToken))
            {
                string refreshToken = savedRefreshToken as string;
                if (!string.IsNullOrEmpty(refreshToken))
                {
                    string refreshed = await RefreshAccessTokenAsync(refreshToken);
                    if (!string.IsNullOrEmpty(refreshed))
                    {
                        return refreshed;
                    }
                }
            }

            // 3. Primera vez: WebAuthenticationBroker captura el protocolo automáticamente sin usar puertos
            string scope = Uri.EscapeDataString("https://www.googleapis.com/auth/photoslibrary.appendonly https://www.googleapis.com/auth/photoslibrary.readonly.appcreateddata");
            string authUrl = string.Format(
                "https://accounts.google.com/o/oauth2/v2/auth?client_id={0}&redirect_uri={1}&response_type=code&scope={2}&access_type=offline&prompt=consent",
                Uri.EscapeDataString(ClientId),
                Uri.EscapeDataString(RedirectUri),
                scope
            );

            Windows.Security.Authentication.Web.WebAuthenticationResult authResult =
                await Windows.Security.Authentication.Web.WebAuthenticationBroker.AuthenticateAsync(
                    Windows.Security.Authentication.Web.WebAuthenticationOptions.None,
                    new Uri(authUrl),
                    new Uri(RedirectUri)
                );

            if (authResult.ResponseStatus != Windows.Security.Authentication.Web.WebAuthenticationStatus.Success)
            {
                throw new Exception("Error o cancelación en login OAuth: " + authResult.ResponseStatus);
            }

            Uri responseUri = new Uri(authResult.ResponseData);
            string code = null;
            foreach (string param in responseUri.Query.TrimStart('?').Split('&'))
            {
                string[] kv = param.Split('=');
                if (kv.Length == 2 && kv[0] == "code")
                {
                    code = Uri.UnescapeDataString(kv[1]);
                    break;
                }
            }

            if (string.IsNullOrEmpty(code))
            {
                throw new Exception("No se recibió el código de autorización.");
            }

            return await ExchangeCodeForTokensAsync(code, RedirectUri);
        }

        private async Task<string> ExchangeCodeForTokensAsync(string code, string redirectUri)
        {
            var values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "code", code },
                { "client_id", ClientId },
                { "redirect_uri", redirectUri },
                { "grant_type", "authorization_code" }
            };

            using (FormUrlEncodedContent content = new FormUrlEncodedContent(values))
            using (HttpResponseMessage res = await _http.PostAsync("https://oauth2.googleapis.com/token", content))
            {
                string json = await res.Content.ReadAsStringAsync();
                res.EnsureSuccessStatusCode();

                JObject tokenObj = JObject.Parse(json);
                string accessToken = (string)tokenObj["access_token"];
                string refreshToken = (string)tokenObj["refresh_token"];
                int expiresIn = (int)tokenObj["expires_in"];

                ApplicationDataContainer localSettings = ApplicationData.Current.LocalSettings;
                localSettings.Values["GoogleAccessToken"] = accessToken;
                localSettings.Values["GoogleTokenExpiry"] = DateTime.UtcNow.AddSeconds(expiresIn).Ticks;
                if (!string.IsNullOrEmpty(refreshToken))
                {
                    localSettings.Values["GoogleRefreshToken"] = refreshToken;
                }

                return accessToken;
            }
        }

        private async Task<string> RefreshAccessTokenAsync(string refreshToken)
        {
            var values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "client_id", ClientId },
                { "refresh_token", refreshToken },
                { "grant_type", "refresh_token" }
            };

            using (FormUrlEncodedContent content = new FormUrlEncodedContent(values))
            using (HttpResponseMessage res = await _http.PostAsync("https://oauth2.googleapis.com/token", content))
            {
                if (!res.IsSuccessStatusCode)
                {
                    ApplicationData.Current.LocalSettings.Values.Remove("GoogleRefreshToken");
                    return null;
                }

                string json = await res.Content.ReadAsStringAsync();
                JObject tokenObj = JObject.Parse(json);
                string accessToken = (string)tokenObj["access_token"];
                int expiresIn = (int)tokenObj["expires_in"];

                ApplicationDataContainer localSettings = ApplicationData.Current.LocalSettings;
                localSettings.Values["GoogleAccessToken"] = accessToken;
                localSettings.Values["GoogleTokenExpiry"] = DateTime.UtcNow.AddSeconds(expiresIn).Ticks;

                return accessToken;
            }
        }

        private async Task<string> GetOrCreateWeddingAlbumAsync(string accessToken)
        {
            ApplicationDataContainer localSettings = ApplicationData.Current.LocalSettings;
            string pageToken = null;

            // 1. Buscar en Google Photos si ya existe un álbum creado por la app con ese nombre
            do
            {
                string listUrl = "https://photoslibrary.googleapis.com/v1/albums?pageSize=50";
                if (!string.IsNullOrEmpty(pageToken))
                {
                    listUrl += "&pageToken=" + Uri.EscapeDataString(pageToken);
                }

                using (HttpRequestMessage listReq = new HttpRequestMessage(HttpMethod.Get, listUrl))
                {
                    listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                    using (HttpResponseMessage listRes = await _http.SendAsync(listReq))
                    {
                        listRes.EnsureSuccessStatusCode();
                        string listJson = await listRes.Content.ReadAsStringAsync();
                        JObject listDoc = JObject.Parse(listJson);

                        JArray albums = listDoc["albums"] as JArray;
                        if (albums != null)
                        {
                            foreach (JObject album in albums)
                            {
                                string title = (string)album["title"];
                                if (string.Equals(title, AlbumTitle, StringComparison.OrdinalIgnoreCase))
                                {
                                    string foundId = (string)album["id"];
                                    string foundUrl = (string)album["productUrl"];

                                    localSettings.Values["WeddingAlbumId"] = foundId;
                                    localSettings.Values["WeddingAlbumUrl"] = foundUrl;
                                    return foundId;
                                }
                            }
                        }

                        pageToken = (string)listDoc["nextPageToken"];
                    }
                }
            } while (!string.IsNullOrEmpty(pageToken));

            // 2. Si no existe ningún álbum con ese nombre, crearlo
            var payload = new
            {
                album = new
                {
                    title = AlbumTitle
                }
            };

            string jsonBody = JsonConvert.SerializeObject(payload);

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "https://photoslibrary.googleapis.com/v1/albums"))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (HttpResponseMessage res = await _http.SendAsync(req))
                {
                    res.EnsureSuccessStatusCode();
                    string jsonResponse = await res.Content.ReadAsStringAsync();
                    JObject doc = JObject.Parse(jsonResponse);
                    string newAlbumId = (string)doc["id"];
                    string albumUrl = (string)doc["productUrl"];

                    localSettings.Values["WeddingAlbumId"] = newAlbumId;
                    localSettings.Values["WeddingAlbumUrl"] = albumUrl;
                    return newAlbumId;
                }
            }
        }
    }
}