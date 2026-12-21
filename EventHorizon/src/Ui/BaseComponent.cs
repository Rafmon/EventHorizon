using EventHorizon.src.Util;
using Microsoft.AspNetCore.Components;

namespace EventHorizon.src.Ui
{
    /// <summary>
    /// Triggers an Update when the language has been changed.
    /// </summary>
    public class BaseComponent : ComponentBase, IDisposable
    {
        [Inject]
        protected I18nHelper I18n { get; set; } = default!;

        private PeriodicTimer? _refreshTimer;

        protected override void OnInitialized()
        {
            I18n.OnLanguageChanged += UpdateUI;
        }

        private void UpdateUI()
        {
            InvokeAsync(StateHasChanged);
        }

        /// <summary>
        /// Re-renders the component periodically. Call it from OnAfterRender(firstRender),
        /// never from OnInitialized(Async): an endless task there blocks the server prerendering.
        /// </summary>
        protected void StartPeriodicRefresh(TimeSpan interval)
        {
            if (_refreshTimer != null) return;

            _refreshTimer = new PeriodicTimer(interval);
            _ = RefreshAsync(_refreshTimer);
        }

        private async Task RefreshAsync(PeriodicTimer timer)
        {
            // WaitForNextTickAsync returns false once the timer is disposed
            while (await timer.WaitForNextTickAsync())
            {
                await InvokeAsync(StateHasChanged);
            }
        }

        public virtual void Dispose()
        {
            I18n.OnLanguageChanged -= UpdateUI;
            _refreshTimer?.Dispose();
        }
    }
}

