using System.Windows;
using System.Windows.Input;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private const string EmptyReplyNotice = "El modelo local no devolvió texto. Prueba otra pregunta u otro modelo instalado.";
        private const string StaleRetrySettings = "La configuración cambió o no se pudo leer. Revísala y envía la pregunta de nuevo.";
        private LuzEntry retryEntry;
        private ChatSettings retrySettings;
        private long retrySettingsRevision;

        private static bool SameRetrySettings(ChatSettings old, ChatSettings current)
        {
            return old != null && current != null && !EngineChanged(old, current) &&
                old.AssistantName == current.AssistantName && old.ResponseStyle == current.ResponseStyle &&
                old.MagnitudeModelId == current.MagnitudeModelId && old.OllamaModelId == current.OllamaModelId &&
                old.SaveHistory == current.SaveHistory && old.UseMemories == current.UseMemories &&
                old.SuggestMemories == current.SuggestMemories && old.AutoSearch == current.AutoSearch &&
                old.EmbeddingModel == current.EmbeddingModel;
        }

        private void OfferRetry(ChatSettings settings)
        {
            retryEntry = activeEntry;
            retrySettings = settings;
            retryEntry.Retry.Visibility = Visibility.Visible;
        }

        private void ForgetRetry()
        {
            if (retryEntry == null) return;
            retryEntry.Retry.Visibility = Visibility.Collapsed;
            retryEntry = null;
            retrySettings = null;
        }

        private void RetryFailedTurn(LuzEntry entry)
        {
            if (entry != retryEntry || entry != activeEntry || !entry.Retry.IsVisible || !entry.Retry.IsEnabled ||
                !CanUseReplyControls(entry)) return;

            var settings = ReadSettings();
            bool sameSettings = SameRetrySettings(retrySettings, settings);
            // Consume the single manual attempt before starting any work or accepting another click.
            ForgetRetry();
            if (!sameSettings)
            {
                entry.ShowRetryGuidance(StaleRetrySettings);
                return;
            }
            Search(entry.QuestionText.Text, settings, retryingFailure: true);
            if (request != null) Keyboard.Focus(entry.View);
        }
    }
}
