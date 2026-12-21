using Microsoft.JSInterop;
using System.ComponentModel;

namespace EventHorizon.src.Util
{
    /// <summary>
    /// Provides translations based on the session based user language settings.
    /// </summary>
    public class I18nHelper
    {
        private String Language = "en";
        private LocalizationService localizationService;
        private readonly IJSRuntime _jsRuntime;

        public event Action? OnLanguageChanged;

        public I18nHelper(LocalizationService localizationService, IJSRuntime jsRuntime)
        {
            this.localizationService = localizationService;
            _jsRuntime = jsRuntime;
        }

        // The language comes from the request cookie (read in _Host.cshtml), because JS interop
        // is not available while the page is prerendered on the server.
        public void UseLanguage(string? language)
        {
            if (!string.IsNullOrEmpty(language) && localizationService.GetAvailableLanguages().ContainsKey(language))
            {
                Language = language;
            }
        }

        public async Task SetLanguageAsync(String newLanguage)
        {
            if (!string.IsNullOrEmpty(newLanguage))
            {
                Language = newLanguage;
                await _jsRuntime.InvokeVoidAsync("setLanguageCookie", newLanguage);
                OnLanguageChanged?.Invoke();
            }
        }


        public bool IsCurrentLanguage(string currentLanguage)
        {
            return Language == currentLanguage;
        }

        // Retrieve the translation from the localization service

        public string Translate(string key)
        {
            return localizationService.Translate(Language, key);
        }

        public string Translate(string key, params object[] args)
        {
            var translation = Translate(key);

            if (args.Length > 0)
            {
                try
                {
                    // Replace placeholders {0}, {1}, etc. with the provided arguments
                    translation = string.Format(translation, args);
                }
                catch (FormatException ex)
                {
                    Console.WriteLine($"Error formatting translation for key '{key}': {ex.Message}");
                }
            }
            return translation;
        }
    }
}
