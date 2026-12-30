using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Vega;

internal static class OverlayTests
{
    private static string scratch;

    [STAThread]
    private static int Main(string[] args)
    {
        scratch = args[0];
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (args.Length == 2 && args[1] == "preview") return PreviewLuz();
        var tests = new Action[] { OrbInvokesAndMoves, OrbCrossesMonitorEdges, OrbRestoresAndRecovers, OrbFallsBackWithoutStorage,
            OrbStartsBrightAndResetsAfterHide, OrbFadesOutsideCursorProximity, OrbStaysBrightWithPanelOpen,
            OrbStaysBrightDuringMouseCapture, OrbStaysBrightWhileGenerating, OrbBrightensAfterInteraction,
            IdleFoldRestoresPanelWithoutTakingFocus, IdleFoldRequiresContinuousInactivity,
            IdleFoldWaitsForReplyAndSpeech, IdleFoldLeavesExplicitControlsInCharge,
            PinPausesFoldAndUnpinRestartsIdle, PinResetsAfterExplicitClose, PinFitsWithExistingControls,
            KeyboardOpensAndFocusesPrompt, KeyboardLeavesScreenPickerAlone,
            HistoryResumeRevealsPanel, ScreenContextPreview, ReviewedTextIsSingleUse, FoldedChatErrorReopensPanel,
            StreamAndDismiss, StopAndReplace, SpeakAndReplay, BlankModel, SettingsError,
            ProviderError, RetryReusesOnlyQuestion, RetryAfterProviderInterruption, RetryIsBounded, RetryRejectsStaleSettings, RetryDoesNotOutliveThread,
            RetryExcludesScreenCancellationAndAlternatives, StreamingControlsFit, CompletedControlsFit, KeepsOnlySuccessfulTurns, BoundsHistory,
            MarkdownStreamsAndStops, MarkdownLayoutAndCode, MarkdownKeepsRawAndPrivate, MarkdownBlockSpacing,
            MarkdownFencesDoNotDependOnLanguage, MarkdownBoldKeepsIsolatedAsterisks, MarkdownTableKeepsEscapedPipes,
            ReplyCopyUsesExactText, ReplyCopyFollowsStreamingAndResume, ReplyCopyFeedbackIsLocalAndTemporary,
            ReplyVersionsFollowSelection, ReplyVersionsReapplyContextLimits, ReplyVersionsPersistOnlySelection,
            ReplyVersionsRejectStaleHistory, ReplyVersionsRestoreOnStopAndFailure, ReplyVersionsRespectPrivacy,
            ReplyVersionsUseCurrentSettingsWithoutRetrieval, ReplyVersionsDoNotRestoreDeletedContext,
            ReplyVersionsCompareAfterContinuing, ReplyVersionsRejectSameAnswerWhenHistoryIsStale, ReplyVersionsRejectBlankRetry,
            ReplyVersionsSelectAfterStaleOptOut, ReplyVersionsRegenerateAfterStaleOptOut,
            EditLatestPersistsAndRestoresContext, EditValidationAndKeyboardCancel, EditKeepsOriginalOnStopAndFailure,
            EditRejectsStalePair, EditRespectsScreenAndOptOut, EditRejectsStorageAndSettingsErrors,
            NewConversationClears, SavedEngineChangeClears, ExternalEngineChangeClears,
            SavesOnlyOptedInCompletions, OptOutInvalidatesPendingSave, NewConversationDetachesSavedThread,
            BrowseAndResumeExplicitly, BrowseUnreadablePreview, DeleteClearsOnlyActiveThread, DeleteAfterOptOutClearsContext,
            DeleteAfterReenableClearsContext, MissingThreadIsNotRecreated, SaveFailureKeepsChatUsable,
            MemoryRequiresExplicitConfirmation, MemoryCommandStopsWithoutChangingHistory, MemoryResolvesCommandAndSuggestion,
            UsesFreshOptedInMemories, MemoryFailuresAreVisible, MemoryAcceptsOpeningPunctuationAfterAddress,
            MemoryUsesLastReadIdentityWithoutChat, SuggestsOnlyAfterReplyAndWaitsForConsent,
            SkipsIndirectAndUnsuccessfulTurns, DiscardsStaleSuggestions, SemanticSearchSettingsRoundTrip,
            AutoSearchRanksBothSources, AutoSearchSkipsOrFailsWithoutMemoryList, AutoSearchDeadline,
            AutoSearchDeadlineIncludesStore, AutoSearchCancel, AutoSearchRejectsStaleResults,
            AutoSearchEmptyResultsWithUnreadableSettings,
            AutoSearchRejectsChangedChatEngine, PanelResizeGestures, PanelResizePreference, PanelResizePreservesChat,
            PanelResizeReportsLockedPreference, PanelResizePrefersMinimumSlots, PanelResizePrefersMinimumSlotsWithSmallOrb,
            PanelResizeMinimumKeepsControlsReachable, PanelResizeWidthOnlyRestoresRenderedSize,
            PanelKeepsOrbBreathingRoom, PanelKeepsLegacyGapAtMinimumFit,
            LuzComposerHasNoVisibleShortcutLegend, LuzComposerScrollsLongDrafts, LuzComposerPreservesGrowthAndShortcuts,
            LuzConversationKeepsReadingPosition, LuzConversationCanJumpAndFollow, LuzConversationKeepsPositionOnSuccess,
            LuzConversationOpensHistoryAtEnd,
            LuzDictationOnlyEditsDraft, LuzKeepsOrderedTurnsAndReadsSelectedReply, LuzWindowControls, LuzManualMinimizeIgnoresHover };
        int passed = 0;
        foreach (Action test in tests)
        {
            try { test(); passed++; Console.WriteLine(test.Method.Name + ": passed"); }
            catch (Exception error) { Console.Error.WriteLine(test.Method.Name + ": " + error.Message); }
        }
        Console.WriteLine("Overlay: " + passed + "/" + tests.Length + " passed.");
        return passed == tests.Length ? 0 : 1;
    }

    private static int PreviewLuz()
    {
        WithOverlay(w =>
        {
            Submit(w, "¿Cómo se ve una respuesta larga?");
            Complete(w, TallReply());
            Submit(w, "Si falla el pago, ¿qué pasa con el pedido y el stock?");
            Complete(w, "## Compensar un pago fallido\n\n" +
                "La saga deshace **solo los pasos completados**, empezando por el más reciente.\n\n" +
                "1. Libera el stock reservado.\n2. Cancela el pedido pendiente.\n\n" +
                "| Paso | Efecto |\n| --- | --- |\n| Stock | Disponible |\n| Pedido | Cancelado |\n\n" +
                "```csharp\n// El pago no llegó a completarse.\nif (!paid) await CancelOrder(\"pago fallido\");\n```\n\n" +
                "- No hay ningún cargo que devolver.");
            Click(w, "Regenerar respuesta");
            Complete(w, "**Primero:** libera el stock reservado.\n\n**Después:** cancela el pedido pendiente.");
            Click(w, "Regenerar respuesta");
            Complete(w, "- El pedido se cancela.\n- El stock vuelve a estar disponible.\n- No se devuelve dinero: no hubo cargo.");
            Click(w, "Versión anterior");
            Click(w, "Versión anterior");
            var frame = new DispatcherFrame();
            w.IsVisibleChanged += delegate { if (!w.IsVisible) frame.Continue = false; };
            LocalChat.Preview = true;
            try { Dispatcher.PushFrame(frame); }
            finally { LocalChat.Preview = false; }
        }, pickScreen: (window, mode) => Task.FromResult<string>(null), copyText: new FakeClipboard().Write);
        return 0;
    }

    private static void ReplyVersionsFollowSelection()
    {
        var clipboard = new FakeClipboard();
        WithOverlay(w =>
        {
            Submit(w, "antes");
            Complete(w, "contexto");
            Submit(w, "repetir");
            Complete(w, "original **uno**");
            var draft = Controls(w).OfType<TextBox>().Single();
            draft.Text = "borrador";
            var regenerate = FindButton(w, "Regenerar respuesta");
            Equal(true, regenerate.IsTabStop && regenerate.Focusable);
            Equal(false, VisibleText(w, "1/1"));
            regenerate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("repetir", LocalChat.Question);
            History("antes", "contexto");
            Equal("borrador", draft.Text);
            Complete(w, "## alternativa");
            Equal(true, VisibleText(w, "alternativa"));
            Click(w, "Regenerar respuesta");
            History("antes", "contexto");
            Complete(w, "tercera");
            var counter = Controls(w).OfType<TextBlock>().Single(x => x.IsVisible && x.Text == "3/3");
            Equal("Versión 3 de 3", AutomationProperties.GetName(counter));
            Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(counter));
            var previous = FindButton(w, "Versión anterior");
            var next = FindButton(w, "Versión siguiente");
            Equal(true, previous.IsTabStop && previous.Focusable);
            Equal(false, next.IsEnabled);
            Click(w, "Versión anterior");
            Equal(true, VisibleText(w, "2/3"));
            Equal(true, VisibleText(w, "alternativa"));
            ClickCopy(CopyButtons(w, "Copiar respuesta completa").Last());
            Equal("## alternativa", clipboard.Writes.Single());
            LastReadButton(w).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("## alternativa", SpeechSynthesizer.Spoken);
            SpeechSynthesizer.Last.Complete();
            Drain();
            Click(w, "Versión anterior");
            Equal(true, VisibleText(w, "1/3"));
            Equal(false, previous.IsEnabled);
            Click(w, "Versión siguiente");
            Submit(w, "seguir");
            History("antes", "contexto", "repetir", "## alternativa");
            previous.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            regenerate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(5, LocalChat.Calls);
            Complete(w, "sigue");
            Equal(true, VisibleText(w, "alternativa"));
            Submit(w, "otra");
            History("antes", "contexto", "repetir", "## alternativa", "seguir", "sigue");
        }, copyText: clipboard.Write);
    }

    private static void ReplyVersionsReapplyContextLimits()
    {
        WithOverlay(w =>
        {
            Submit(w, "antecedente");
            Complete(w, "retener");
            Submit(w, "última");
            Complete(w, new string('x', 16000));
            Click(w, "Regenerar respuesta");
            History("antecedente", "retener");
            Complete(w, "ahora cabe");
            Click(w, "Versión anterior");
            Click(w, "Versión siguiente");
            Submit(w, "continuar");
            History("antecedente", "retener", "última", "ahora cabe");
        });
    }

    private static void ReplyVersionsPersistOnlySelection()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-history", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "primera");
            Complete(w, "una");
            Submit(w, "segunda");
            Complete(w, "dos");
            var id = store.ListThreads().Single().Id;
            long? turnId = store.ReadThread(id).LastTurnId;
            Click(w, "Regenerar respuesta");
            Complete(w, "otra dos");
            Equal("primera=una|segunda=otra dos", SavedTurns(store.ReadThread(id)));
            Click(w, "Versión anterior");
            Equal("primera=una|segunda=dos", SavedTurns(store.ReadThread(id)));
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            Equal(false, VisibleText(w, "otra dos"));
            Click(w, "Regenerar respuesta");
            History("primera", "una");
            Complete(w, "desde historial");
            Equal(turnId, store.ReadThread(id).LastTurnId);
            Equal("primera=una|segunda=desde historial", SavedTurns(store.ReadThread(id)));
            Equal(1, store.ListThreads().Length);
        }, store);
    }

    private static void ReplyVersionsRejectStaleHistory()
    {
        string path = Path.Combine(scratch, "version-stale", "history.sqlite3");
        var store = new HistoryStore(path);
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "pregunta");
            Complete(w, "original");
            var id = store.ListThreads().Single().Id;
            Click(w, "Regenerar respuesta");
            Complete(w, "seleccionada");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Click(w, "Versión anterior");
                Equal(true, VisibleText(w, "No se pudo guardar la versión en el historial. Se conservó la versión anterior."));
                Equal(true, VisibleText(w, "2/2"));
                Equal(true, VisibleText(w, "seleccionada"));
            }
            Equal("pregunta=seleccionada", SavedTurns(store.ReadThread(id)));
            Equal(true, store.AppendTurn(id, "externa", "guardar"));
            var snapshot = SavedTurns(store.ReadThread(id));
            Click(w, "Versión anterior");
            Equal(true, VisibleText(w, "2/2"));
            Equal(true, VisibleText(w, "seleccionada"));
            Equal(true, VisibleText(w, "No se cambió la versión: el historial ya no coincide con esta respuesta."));
            Equal(snapshot, SavedTurns(store.ReadThread(id)));
            Submit(w, "sigue");
            History("pregunta", "seleccionada");
        }, store);
    }

    private static void ReplyVersionsRestoreOnStopAndFailure()
    {
        WithOverlay(w =>
        {
            Submit(w, "base");
            Complete(w, "respuesta disponible");
            Click(w, "Regenerar respuesta");
            var delta = LocalChat.Delta;
            var completion = LocalChat.Completion;
            var token = LocalChat.Token;
            delta("parcial");
            Click(w, "Detener");
            Equal(true, token.IsCancellationRequested);
            Click(w, "Regenerar respuesta");
            delta("atrasado");
            completion.SetResult(true);
            LocalChat.Delta("fallida");
            LocalChat.Completion.SetException(new InvalidOperationException("Error del motor"));
            Wait(() => VisibleText(w, "Error del motor"));
            Equal(true, VisibleText(w, "respuesta disponible"));
            Equal(false, VisibleText(w, "parcial"));
            Equal(false, VisibleText(w, "fallida"));
            Equal(false, VisibleText(w, "atrasado"));
            Equal(false, VisibleText(w, "2/2"));
            Submit(w, "sigue");
            History("base", "respuesta disponible");
        });
    }

    private static void ReplyVersionsRespectPrivacy()
    {
        const string quote = "texto privado de pantalla";
        var store = new HistoryStore(Path.Combine(scratch, "version-privacy", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Click(w, "Seleccionar texto");
            Wait(() => VisibleText(w, quote));
            Submit(w, "de la pantalla");
            Complete(w, "incluye " + quote);
            Equal(0, CopyButtons(w, "Regenerar respuesta").Length);
            Equal(0, store.ListThreads().Length);
            Submit(w, "sin la pantalla");
            Complete(w, "guardada");
            Click(w, "Seleccionar texto");
            Wait(() => VisibleText(w, quote));
            Click(w, "Regenerar respuesta");
            History();
            Equal(null, LocalChat.ScreenText);
            SetHistory(w, false);
            Complete(w, "solo sesión");
            Equal(true, VisibleText(w, quote));
            Equal("sin la pantalla=guardada", SavedTurns(store.ReadThread(store.ListThreads().Single().Id)));
            Submit(w, "usar adjunto después");
            Equal(quote, LocalChat.ScreenText);
            History("sin la pantalla", "solo sesión");
        }, store, pickScreen: (window, mode) => Task.FromResult(quote));
    }

    private static void ReplyVersionsUseCurrentSettingsWithoutRetrieval()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-search", "history.sqlite3"));
        var memories = new MemoryStore(Path.Combine(scratch, "version-search", "memories.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "consulta para recuperar");
            Complete(w, "respuesta guardada");
            SettingsStore.Current = new ChatSettings("Otra", "Detallada", ChatProvider.Ollama, "magnitude:small", "local:small",
                saveHistory: true, embeddingModel: "embed", autoSearch: true);
            LocalChat.Scorer = (model, query, texts, token) => Task.FromResult(texts.Select(_ => 1.0).ToArray());
            Click(w, "Regenerar respuesta");
            Equal(2, LocalChat.Calls);
            Equal(0, LocalChat.ScoreCalls);
            Equal(null, LocalChat.PersonalMemories);
            Equal(SettingsStore.Current.SystemPrompt, LocalChat.System);
            SettingsStore.Current = new ChatSettings("Otra", "Detallada", ChatProvider.Ollama, "magnitude:small", "local:other",
                saveHistory: true);
            LocalChat.Delta("respuesta del motor anterior");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "No se cambió la versión: la configuración cambió o no se pudo leer."));
            Equal(true, VisibleText(w, "respuesta guardada"));
            Equal(false, VisibleText(w, "respuesta del motor anterior"));
            Equal("consulta para recuperar=respuesta guardada", SavedTurns(store.ReadThread(store.ListThreads().Single().Id)));
            Click(w, "Regenerar respuesta");
            Equal(2, LocalChat.Calls);
        }, store, () => memories);
    }

    private static void ReplyVersionsDoNotRestoreDeletedContext()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-delete", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "borrar");
            Complete(w, "contexto guardado");
            SetHistory(w, false);
            Submit(w, "local");
            Complete(w, new string('x', 16000));
            Equal(true, w.DeleteThread(store.ListThreads().Single().Id));
            Equal(0, store.ListThreads().Length);
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            Equal(0, CopyButtons(w, "Regenerar respuesta").Length);
            Submit(w, "sigue sin lo borrado");
            History();
        }, store);
    }

    private static void ReplyVersionsCompareAfterContinuing()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-compare", "history.sqlite3"));
        var clipboard = new FakeClipboard();
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "primera");
            Complete(w, "## alternativa original");
            var regenerate = FindButton(w, "Regenerar respuesta");
            Click(w, "Regenerar respuesta");
            Complete(w, "respuesta elegida");
            Submit(w, "segunda");
            Complete(w, "continúa");
            Equal(false, regenerate.IsVisible);
            var compare = FindButton(w, "Comparar versión anterior");
            Equal(true, compare.IsTabStop && compare.Focusable && compare.IsEnabled);
            Click(w, "Comparar versión anterior");
            Equal(true, VisibleText(w, "alternativa original"));
            Equal(true, VisibleText(w, "Ver 1/2 · elegida 2"));
            Equal(false, compare.IsEnabled);
            ClickCopy(CopyButtons(w, "Copiar respuesta completa").First());
            Equal("## alternativa original", clipboard.Writes.Single());
            CopyButtons(w, "Reproducir de nuevo").First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("## alternativa original", SpeechSynthesizer.Spoken);
            SpeechSynthesizer.Last.Complete();
            Drain();
            Click(w, "Comparar versión siguiente");
            Equal(true, VisibleText(w, "respuesta elegida"));
            Click(w, "Comparar versión anterior");
            regenerate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(3, LocalChat.Calls);
            Equal("primera=respuesta elegida|segunda=continúa", SavedTurns(store.ReadThread(store.ListThreads().Single().Id)));
            Submit(w, "tercera");
            History("primera", "respuesta elegida", "segunda", "continúa");
        }, store, copyText: clipboard.Write);
    }

    private static void ReplyVersionsRejectSameAnswerWhenHistoryIsStale()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-same-stale", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "confirmación");
            Complete(w, "yes");
            Click(w, "Regenerar respuesta");
            Complete(w, "yes");
            Equal(true, VisibleText(w, "2/2"));
            var id = store.ListThreads().Single().Id;
            var turnId = store.ReadThread(id).LastTurnId.Value;
            Equal(true, store.TryReplaceLastAnswer(id, turnId, "confirmación", "yes", "respuesta externa"));
            Click(w, "Regenerar respuesta");
            LocalChat.Delta("yes");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "No se cambió la versión: el historial ya no coincide con esta respuesta."));
            Equal(true, VisibleText(w, "yes"));
            Equal(true, VisibleText(w, "2/2"));
            Equal(false, VisibleText(w, "3/3"));
            Click(w, "Regenerar respuesta");
            Click(w, "Versión anterior");
            Equal(3, LocalChat.Calls);
            Equal(true, VisibleText(w, "2/2"));
            Equal(turnId, store.ReadThread(id).LastTurnId.Value);
            Equal("confirmación=respuesta externa", SavedTurns(store.ReadThread(id)));
        }, store);
    }

    private static void ReplyVersionsSelectAfterStaleOptOut() { ReplyVersionsAfterStaleOptOut(false); }

    private static void ReplyVersionsRegenerateAfterStaleOptOut() { ReplyVersionsAfterStaleOptOut(true); }

    private static void ReplyVersionsAfterStaleOptOut(bool regenerate)
    {
        string path = Path.Combine(scratch, "version-stale-optout-" + regenerate, "history.sqlite3");
        var store = new HistoryStore(path);
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "pregunta");
            Complete(w, "primera");
            Click(w, "Regenerar respuesta");
            Complete(w, "segunda");
            var id = store.ListThreads().Single().Id;
            Equal(true, store.AppendTurn(id, "externa", "guardar"));
            var savedBytes = File.ReadAllBytes(path);
            Click(w, "Versión anterior");
            Equal(true, VisibleText(w, "No se cambió la versión: el historial ya no coincide con esta respuesta."));
            Equal(true, VisibleText(w, "segunda"));
            SetHistory(w, false);
            if (regenerate)
            {
                Click(w, "Regenerar respuesta");
                Equal(3, LocalChat.Calls);
                Equal("pregunta", LocalChat.Question);
                History();
                Complete(w, "tercera");
            }
            else Click(w, "Versión anterior");
            string chosen = regenerate ? "tercera" : "primera";
            Equal(true, VisibleText(w, chosen));
            Submit(w, "continúa");
            History("pregunta", chosen);
            Complete(w, "continúa sin guardar");
            Equal(true, savedBytes.SequenceEqual(File.ReadAllBytes(path)));
            SetHistory(w, true);
            Submit(w, "nuevo intercambio guardado");
            Complete(w, "nuevo hilo");
            Equal(2, store.ListThreads().Length);
            Equal("pregunta=segunda|externa=guardar", SavedTurns(store.ReadThread(id)));
        }, store);
    }

    private static void ReplyVersionsRejectBlankRetry()
    {
        var store = new HistoryStore(Path.Combine(scratch, "version-blank", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "pregunta");
            Complete(w, "respuesta original");
            var id = store.ListThreads().Single().Id;
            Click(w, "Regenerar respuesta");
            LocalChat.Delta(" \t\r\n");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "El modelo local no devolvió texto. Prueba otra pregunta u otro modelo instalado."));
            Equal(true, VisibleText(w, "respuesta original"));
            Equal(false, VisibleText(w, "2/2"));
            Equal("pregunta=respuesta original", SavedTurns(store.ReadThread(id)));
            Submit(w, "continúa");
            History("pregunta", "respuesta original");
        }, store);
    }

    private static void EditLatestPersistsAndRestoresContext()
    {
        var store = new HistoryStore(Path.Combine(scratch, "edit-latest", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Equal(0, CopyButtons(w, "Editar mensaje").Length);
            Submit(w, "primera");
            Complete(w, "una");
            Submit(w, "segunda");
            Equal(0, CopyButtons(w, "Editar mensaje").Length);
            Complete(w, "dos");
            Click(w, "Regenerar respuesta");
            Complete(w, "alternativa elegida");
            var id = store.ListThreads().Single().Id;
            var turnId = store.ReadThread(id).LastTurnId;
            var draft = Controls(w).OfType<TextBox>().Single();
            draft.Text = "otro borrador";
            var editor = Edit(w, " segunda corregida ");
            KeyOn(w, editor, Key.Enter);
            Equal("segunda corregida", LocalChat.Question);
            History("primera", "una");
            Equal("otro borrador", draft.Text);
            Equal(true, VisibleText(w, "segunda"));
            Equal(true, VisibleText(w, "alternativa elegida"));
            Equal("primera=una|segunda=alternativa elegida", SavedTurns(store.ReadThread(id)));
            Complete(w, "dos corregida");
            Equal(false, VisibleText(w, "segunda"));
            Equal(true, VisibleText(w, "segunda corregida"));
            Equal(0, CopyButtons(w, "Versión anterior").Length);
            Equal(turnId, store.ReadThread(id).LastTurnId);
            Equal("primera=una|segunda corregida=dos corregida", SavedTurns(store.ReadThread(id)));
            Equal("otro borrador", draft.Text);
            w.Dismiss();
            w.InvokeFromHotkey(new Point());
            Equal(true, VisibleText(w, "segunda corregida"));
            Equal("otro borrador", draft.Text);
            Equal(null, w.ResumeThread(id));
            w.InvokeFromHotkey(new Point());
            Edit(w, "tercera versión");
            Click(w, "Confirmar edición");
            History("primera", "una");
            Complete(w, "tres");
            Equal("primera=una|tercera versión=tres", SavedTurns(store.ReadThread(id)));
            Submit(w, "sigue");
            History("primera", "una", "tercera versión", "tres");
        }, store);
    }

    private static void EditValidationAndKeyboardCancel()
    {
        WithOverlay(w =>
        {
            Submit(w, "base");
            Complete(w, "respuesta");
            var editor = Edit(w, " base ");
            Equal(false, FindButton(w, "Confirmar edición").IsEnabled);
            KeyOn(w, editor, Key.Enter);
            editor.Text = " \t\r\n";
            Equal(false, FindButton(w, "Confirmar edición").IsEnabled);
            KeyOn(w, editor, Key.Enter);
            Equal(1, LocalChat.Calls);
            editor.Text = "no enviar";
            KeyOn(w, editor, Key.Escape);
            Equal(true, w.IsVisible);
            Equal(false, Controls(w).OfType<TextBox>().Any(t => t.IsVisible && t == editor));
            Equal(true, VisibleText(w, "respuesta"));
            editor = Edit(w, "tampoco enviar");
            Click(w, "Cancelar edición");
            Equal("base", Edit(w, null).Text);
            w.Dismiss();
            w.InvokeFromHotkey(new Point());
            Equal("base", Edit(w, null).Text);
            Equal(1, LocalChat.Calls);
        });
    }

    private static void EditKeepsOriginalOnStopAndFailure()
    {
        WithOverlay(w =>
        {
            Submit(w, "base");
            Complete(w, "original");
            Click(w, "Regenerar respuesta");
            Complete(w, "alternativa");
            Edit(w, "interrumpida");
            Click(w, "Confirmar edición");
            var delta = LocalChat.Delta;
            var completion = LocalChat.Completion;
            var token = LocalChat.Token;
            delta("parcial");
            KeyOn(w, w, Key.Escape);
            Equal(true, token.IsCancellationRequested);
            Edit(w, "fallida");
            Click(w, "Confirmar edición");
            delta("atrasada");
            completion.SetResult(true);
            LocalChat.Delta("secreto del intento");
            LocalChat.Completion.SetException(new InvalidOperationException("secreto del intento"));
            Wait(() => VisibleText(w, "No se pudo generar una respuesta para la edición. Se conservó el intercambio original."));
            Equal(true, VisibleText(w, "base"));
            Equal(true, VisibleText(w, "alternativa"));
            Equal(true, VisibleText(w, "2/2"));
            foreach (var text in new[] { "parcial", "atrasada", "fallida", "secreto del intento" })
                Equal(false, VisibleText(w, text));
            Click(w, "Versión anterior");
            Submit(w, "sigue");
            History("base", "original");
        });
    }

    private static void EditRejectsStalePair()
    {
        var store = new HistoryStore(Path.Combine(scratch, "edit-stale", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "base");
            Complete(w, "original");
            var id = store.ListThreads().Single().Id;
            Edit(w, "cambio");
            Click(w, "Confirmar edición");
            Equal(true, store.TryReplaceLastTurn(id, store.ReadThread(id).LastTurnId.Value,
                "base", "original", "otra pregunta", "original"));
            LocalChat.Delta("no aplicar");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "No se guardó la edición: el historial ya no coincide con este intercambio."));
            Equal("otra pregunta=original", SavedTurns(store.ReadThread(id)));
            Equal(true, VisibleText(w, "base"));
            Equal(true, VisibleText(w, "original"));
            Equal(false, VisibleText(w, "no aplicar"));
            Submit(w, "sigue");
            History("base", "original");
        }, store);
    }

    private static void EditRespectsScreenAndOptOut()
    {
        const string quote = "texto privado de pantalla";
        var store = new HistoryStore(Path.Combine(scratch, "edit-private", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Click(w, "Seleccionar texto");
            Submit(w, "pantalla");
            Complete(w, quote);
            Equal(0, CopyButtons(w, "Editar mensaje").Length);
            Submit(w, "normal");
            Complete(w, "guardada");
            var id = store.ListThreads().Single().Id;
            SettingsStore.Current = new ChatSettings("Otra", "Breve", ChatProvider.Ollama, "magnitude:small", "local:small",
                saveHistory: true, embeddingModel: "embed", autoSearch: true);
            Click(w, "Seleccionar texto");
            Edit(w, "normal editada");
            Click(w, "Confirmar edición");
            History();
            Equal(null, LocalChat.ScreenText);
            Equal(0, LocalChat.ScoreCalls);
            SetHistory(w, false);
            SetHistory(w, true);
            Complete(w, "solo sesión");
            Equal(true, VisibleText(w, quote));
            Equal("normal=guardada", SavedTurns(store.ReadThread(id)));
            Submit(w, "usar adjunto");
            Equal(quote, LocalChat.ScreenText);
            History("normal editada", "solo sesión");
        }, store, pickScreen: (window, mode) => Task.FromResult(quote));
    }

    private static void EditRejectsStorageAndSettingsErrors()
    {
        var path = Path.Combine(scratch, "edit-errors", "history.sqlite3");
        var store = new HistoryStore(path);
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "base");
            Complete(w, "original");
            var id = store.ListThreads().Single().Id;
            Edit(w, "sin acceso");
            Click(w, "Confirmar edición");
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                LocalChat.Delta("no aplicar");
                LocalChat.Completion.SetResult(true);
                Wait(() => VisibleText(w, "No se pudo guardar la edición en el historial. Se conservó el intercambio original."));
            }
            Edit(w, "otro modelo");
            Click(w, "Confirmar edición");
            SettingsStore.Current = new ChatSettings("Otra", "Breve", ChatProvider.Ollama, "magnitude:small", "local:other", true);
            LocalChat.Delta("del motor anterior");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "No se aplicó la edición: la configuración cambió o no se pudo leer."));
            Equal("base=original", SavedTurns(store.ReadThread(id)));
            Equal(true, VisibleText(w, "base"));
            Equal(true, VisibleText(w, "original"));
            Equal(false, VisibleText(w, "no aplicar"));
            Equal(false, VisibleText(w, "del motor anterior"));
        }, store);
    }

    private static TextBox Edit(Overlay w, string question)
    {
        Click(w, "Editar mensaje");
        var editor = Controls(w).OfType<TextBox>().Single(t => t.IsVisible && AutomationProperties.GetName(t) == "Editar mensaje enviado");
        Equal(true, editor.Focusable);
        if (question != null) editor.Text = question;
        return editor;
    }

    private static void KeyOn(Overlay w, UIElement target, Key key)
    {
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Drain();
    }

    private static void Click(Overlay w, string name)
    {
        var button = FindButton(w, name);
        Equal(true, button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drain();
    }

    private static void LuzDictationOnlyEditsDraft()
    {
        var history = new HistoryStore(Path.Combine(scratch, "luz-dictation", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            var draft = Controls(w).OfType<TextBox>().Single();
            Equal(false, FindButton(w, "Enviar pregunta").IsEnabled);
            Equal(false, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && (x.Text == "Tú" || x.Text == "Vega")));
            draft.Text = "Borrador";
            FindButton(w, "Dictar (demo sin grabación)").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("Borrador ¿Puedes explicarme el orden de las compensaciones?", draft.Text);
            Equal(draft.Text.Length, draft.CaretIndex);
            Equal(true, draft.IsKeyboardFocused);
            Equal(true, FindButton(w, "Enviar pregunta").IsEnabled);
            Equal(true, VisibleText(w, "Dictado simulado: texto de ejemplo añadido. No se grabó ni se envió nada."));
            Equal(0, LocalChat.Calls);
            Equal(null, SpeechSynthesizer.Spoken);
            Equal(0, history.ListThreads().Length);
        }, history);
    }

    private static void LuzKeepsOrderedTurnsAndReadsSelectedReply()
    {
        WithOverlay(w =>
        {
            Submit(w, "Pregunta uno");
            Complete(w, "Respuesta uno");
            Submit(w, "Pregunta dos");
            Complete(w, "Respuesta dos");
            var wanted = new[] { "Tú", "Pregunta uno", "Vega", "Respuesta uno", "Tú", "Pregunta dos", "Vega", "Respuesta dos" };
            var actual = Controls(w).OfType<TextBlock>().Where(x => x.IsVisible).Select(RenderedText).Where(wanted.Contains);
            Equal(string.Join("|", wanted), string.Join("|", actual));
            Equal(1, LocalChat.History.Length);
            Equal(Tuple.Create("Pregunta uno", "Respuesta uno"), LocalChat.History[0]);
            var read = Controls(w).OfType<Button>().Where(x => x.IsVisible && AutomationProperties.GetName(x) == "Reproducir de nuevo").ToArray();
            Equal(2, read.Length);
            read[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("Respuesta uno", SpeechSynthesizer.Spoken);
            FindButton(w, "Detener lectura").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "Respuesta dos"));
            Equal(2, LocalChat.Calls);
            w.NewConversation();
            w.InvokeFromHotkey(new Point());
            Equal(false, VisibleText(w, "Respuesta uno"));
            Equal(false, VisibleText(w, "Respuesta dos"));
        });
    }

    private const string JumpToEndLabel = "Ir al final de la conversación";

    private static void LuzComposerHasNoVisibleShortcutLegend()
    {
        const string shortcuts = "Enter: enviar · Mayús + Enter: salto de línea";
        string path = Path.Combine(scratch, "narrow-composer-size.txt");
        File.WriteAllText(path, "240|450");
        WithOverlay(w =>
        {
            Near(240, ChatPanel(w).ActualWidth);
            Equal(false, VisibleText(w, shortcuts));
            var draft = Controls(w).OfType<TextBox>().Single();
            Equal("Enter envía la pregunta. Mayús + Enter añade una línea. Usa «Vega, recuerda que…» para proponer un recuerdo local.",
                AutomationProperties.GetHelpText(draft));
        }, workAreas: () => new[] { PrimaryWork }, panelSizePath: path);
    }

    private static void LuzConversationKeepsReadingPosition()
    {
        WithOverlay(w =>
        {
            Submit(w, "Primera pregunta");
            Complete(w, TallReply());
            Submit(w, "Segunda pregunta");
            var viewer = ConversationViewer(w);
            viewer.ScrollToVerticalOffset(48);
            Drain();
            Near(48, viewer.VerticalOffset);
            LocalChat.Delta(TallReply());
            Drain();
            Near(48, viewer.VerticalOffset);

            LocalChat.Completion.SetException(new InvalidOperationException("No se pudo completar esta respuesta."));
            Wait(() => VisibleText(w, "No se pudo completar esta respuesta."));
            Drain();
            Near(48, viewer.VerticalOffset);
        });
    }

    private static void LuzConversationCanJumpAndFollow()
    {
        WithOverlay(w =>
        {
            var viewer = ConversationViewer(w);
            AssertConversationAtEnd(w, viewer);
            Submit(w, "Pregunta larga");
            LocalChat.Delta(TallReply());
            Drain();
            Equal(true, viewer.ScrollableHeight > 96);
            AssertConversationAtEnd(w, viewer);
            viewer.ScrollToVerticalOffset(48);
            Drain();
            Near(48, viewer.VerticalOffset);
            var jump = FindButton(w, JumpToEndLabel);
            Equal(true, jump.Focusable && jump.IsTabStop && jump.IsEnabled);
            // Returning manually also hides the control; leaving the end brings it back.
            viewer.ScrollToBottom();
            AssertConversationAtEnd(w, viewer);
            viewer.ScrollToVerticalOffset(48);
            Drain();
            jump = FindButton(w, JumpToEndLabel);
            Equal(true, jump.Focus());
            jump.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertConversationAtEnd(w, viewer);
            Equal(true, viewer.IsKeyboardFocused);

            LocalChat.Delta(TallReply() + "\n- Último punto");
            Drain();
            AssertConversationAtEnd(w, viewer);
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, "Reproduciendo respuesta"));
            AssertConversationAtEnd(w, viewer);
            SpeechSynthesizer.Last.Complete();
            Wait(() => VisibleText(w, "Respuesta disponible"));

            viewer.ScrollToVerticalOffset(48);
            Drain();
            Near(48, viewer.VerticalOffset);
            Submit(w, "Otra pregunta");
            AssertConversationAtEnd(w, viewer);
        });
    }

    private static void LuzConversationKeepsPositionOnSuccess()
    {
        WithOverlay(w =>
        {
            Submit(w, "Primera pregunta");
            Complete(w, TallReply());
            SetSuggestions(w, true);
            Submit(w, "Prefiero respuestas breves");
            var viewer = ConversationViewer(w);
            viewer.ScrollToVerticalOffset(48);
            Drain();
            Near(48, viewer.VerticalOffset);
            Complete(w, TallReply() + "\n- Último punto");
            Equal(true, HasMemoryConfirmation(w));
            Near(48, viewer.VerticalOffset);
        });
    }

    private static void LuzConversationOpensHistoryAtEnd()
    {
        var store = new HistoryStore(Path.Combine(scratch, "luz-scroll-history", "history.sqlite3"));
        var id = store.CreateThread(ChatProvider.Ollama, "local:small", "Pregunta guardada", TallReply());
        WithOverlay(w =>
        {
            Submit(w, "Pregunta actual");
            Complete(w, TallReply());
            var viewer = ConversationViewer(w);
            viewer.ScrollToTop();
            Drain();
            Near(0, viewer.VerticalOffset);
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            AssertConversationAtEnd(w, viewer);
            Equal(true, VisibleText(w, "Pregunta guardada"));
            Equal(true, viewer.ScrollableHeight > 96);
            Equal(1, LocalChat.Calls);
            Equal(1, store.ReadThread(id).Turns.Length);
        }, store);
    }

    private static ScrollViewer ConversationViewer(Window w)
    {
        return Controls(w).OfType<ScrollViewer>().Single(v => AutomationProperties.GetName(v) == "Conversación");
    }

    private static string TallReply()
    {
        return string.Concat(Enumerable.Repeat("\n\nUna línea de la respuesta.", 32));
    }

    private static void AssertConversationAtEnd(Window w, ScrollViewer viewer)
    {
        Drain();
        Near(viewer.ScrollableHeight, viewer.VerticalOffset);
        Equal(false, Controls(w).OfType<Button>().Any(b => b.IsVisible && AutomationProperties.GetName(b) == JumpToEndLabel));
    }

    private static void LuzComposerScrollsLongDrafts()
    {
        WithOverlay(w =>
        {
            var draft = Controls(w).OfType<TextBox>().Single();
            var host = (ScrollViewer)draft.Template.FindName("PART_ContentHost", draft);
            Equal(Visibility.Collapsed, host.ComputedVerticalScrollBarVisibility);
            var text = string.Join("\n", Enumerable.Range(1, 24).Select(line => "Línea " + line));
            draft.Text = text;
            Drain();
            Equal(Visibility.Visible, host.ComputedVerticalScrollBarVisibility);
            host.ScrollToBottom();
            Drain();
            Equal(true, draft.VerticalOffset > 0);
            host.ScrollToTop();
            Drain();
            Equal(0d, draft.VerticalOffset);
            Equal(text, draft.Text);
            Equal(0, LocalChat.Calls);
            draft.Clear();
            Drain();
            Equal(Visibility.Collapsed, host.ComputedVerticalScrollBarVisibility);
        });
    }

    private static void LuzComposerPreservesGrowthAndShortcuts()
    {
        WithOverlay(w =>
        {
            var draft = Controls(w).OfType<TextBox>().Single();
            double emptyHeight = draft.ActualHeight;
            draft.Text = "Primera\r\nSegunda\r\nTercera";
            draft.CaretIndex = draft.Text.Length;
            // Invoke WPF's Shift+Enter editing command without pressing a global modifier.
            EditingCommands.EnterLineBreak.Execute(null, draft);
            draft.SelectedText = "Cuarta";
            Drain();
            const string question = "Primera\r\nSegunda\r\nTercera\r\nCuarta";
            Equal(question, draft.Text);
            Equal(0, LocalChat.Calls);
            Equal(true, draft.ActualHeight > emptyHeight && draft.ActualHeight < 125);
            draft.Text = string.Join("\n", Enumerable.Repeat("Línea", 24));
            Drain();
            Equal(125d, draft.ActualHeight);
            PressEnter(w, question);
            Equal(1, LocalChat.Calls);
            Equal(question, LocalChat.Question);
            Equal("", draft.Text);
            Equal(emptyHeight, draft.ActualHeight);
        });
    }

    private static void LuzWindowControls()
    {
        string path = Path.Combine(scratch, "luz-window-size");
        File.WriteAllText(path, "470|320");
        WithOverlay(w =>
        {
            var panel = ChatPanel(w);
            var orb = Controls(w).OfType<Orb>().Single();
            Drain();
            var before = ScreenBounds(w, panel);
            var orbBefore = ScreenBounds(w, orb);
            var draft = Controls(w).OfType<TextBox>().Single();
            draft.Text = "borrador";
            FindButton(w, "Maximizar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            var large = ScreenBounds(w, panel);
            Equal(true, large.Width > before.Width && large.Height > before.Height);
            Equal(true, ResizeWork.Contains(large));
            Near(orbBefore.Left, ScreenBounds(w, orb).Left);
            Near(orbBefore.Top, ScreenBounds(w, orb).Top);
            Equal("470|320", File.ReadAllText(path));
            FindButton(w, "Restaurar tamaño").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            var restored = ScreenBounds(w, panel);
            Near(before.Left, restored.Left);
            Near(before.Top, restored.Top);
            Near(before.Width, restored.Width);
            Near(before.Height, restored.Height);
            FindPin(w).IsChecked = true;
            FindButton(w, "Minimizar al orbe").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, w.IsVisible && orb.IsVisible);
            Equal(false, panel.IsVisible);
            Equal(true, FindButton(w, "Orbe de Vega").IsKeyboardFocused);
            OpenPanel(w);
            Equal(false, FindPin(w).IsChecked == true);
            Equal("borrador", draft.Text);
            Equal(true, draft.IsKeyboardFocused);
            FindButton(w, "Cerrar (Esc)").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, w.IsVisible);
            Equal(0, LocalChat.Calls);
            Equal("470|320", File.ReadAllText(path));
        }, workAreas: () => new[] { ResizeWork }, panelSizePath: path);
    }

    private static Border ChatPanel(Overlay w)
    {
        return Controls(w).OfType<Border>().Single(b => AutomationProperties.GetName(b) == "Consulta a Vega");
    }

    private static FrameworkElement Grip(Overlay w, string edge)
    {
        var grip = Controls(w).OfType<FrameworkElement>().SingleOrDefault(e => e.Name == "Resize" + edge);
        if (grip == null) throw new Exception("Missing resize grip: " + edge);
        return grip;
    }

    private static void GripMouse(FrameworkElement grip, RoutedEvent route, int clicks = 1)
    {
        var mouse = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = route };
        if (clicks != 1)
            typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(mouse, new object[] { clicks });
        grip.RaiseEvent(mouse);
        Equal(true, mouse.Handled);
    }

    private static void Resize(FrameworkElement grip, ref Point? pointer, Vector delta, Action during = null)
    {
        var scale = PresentationSource.FromVisual(grip).CompositionTarget.TransformToDevice;
        pointer = grip.PointToScreen(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
        GripMouse(grip, UIElement.PreviewMouseLeftButtonDownEvent);
        Equal(true, grip.IsMouseCaptured);
        pointer += scale.Transform(delta);
        var move = new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.PreviewMouseMoveEvent };
        grip.RaiseEvent(move);
        Equal(true, move.Handled);
        Drain();
        if (during != null) during();
        GripMouse(grip, UIElement.PreviewMouseLeftButtonUpEvent);
        Equal(false, grip.IsMouseCaptured);
        Drain();
    }

    private static readonly Rect ResizeWork = new Rect(-1200, -180, 1180, 900);
    private const string PanelSizeWarning = "No se pudo guardar el cambio de tamaño. Solo se aplicó en esta sesión.";

    private static void PanelResizeGestures()
    {
        string orbPath = Path.Combine(scratch, "resize-orb");
        File.WriteAllText(orbPath, "-230|180");
        var edges = new[] { "Left", "Right", "Top", "Bottom", "TopLeft", "TopRight", "BottomLeft", "BottomRight" };
        var cursors = new[] { Cursors.SizeWE, Cursors.SizeWE, Cursors.SizeNS, Cursors.SizeNS,
            Cursors.SizeNWSE, Cursors.SizeNESW, Cursors.SizeNESW, Cursors.SizeNWSE };
        for (int i = 0; i < edges.Length; i++)
        {
            string edge = edges[i];
            Point? pointer = null;
            WithOverlay(w =>
            {
                Drain();
                var grip = Grip(w, edge);
                Equal(cursors[i], grip.Cursor);
                var center = grip.TranslatePoint(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2), w);
                Equal(grip, w.InputHitTest(center));
                var panel = ChatPanel(w);
                var start = ScreenBounds(w, panel);
                bool left = edge.Contains("Left"), right = edge.Contains("Right");
                bool top = edge.Contains("Top"), bottom = edge.Contains("Bottom");
                var delta = new Vector(left || right ? -28 : 0, top ? -36 : bottom ? 36 : 0);
                Action verify = () =>
                {
                    var end = ScreenBounds(w, panel);
                    Near(start.Left + (left ? delta.X : 0), end.Left);
                    Near(start.Right + (right ? delta.X : 0), end.Right);
                    Near(start.Top + (top ? delta.Y : 0), end.Top);
                    Near(start.Bottom + (bottom ? delta.Y : 0), end.Bottom);
                    AssertDock(w, -230, 180);
                };
                Resize(grip, ref pointer, delta, verify);
                verify();
            }, workAreas: () => new[] { ResizeWork }, positionPath: orbPath, cursorScreenPosition: () => pointer);
            Equal("-230|180", File.ReadAllText(orbPath));
        }
    }

    private static void PanelResizePreference()
    {
        var area = ResizeWork;
        var small = new Rect(-500, -130, 370, 310);
        string path = Path.Combine(scratch, "resize-size");
        Point? pointer = null;
        Size initial = Size.Empty, saved = Size.Empty;
        WithOverlay(w =>
        {
            var panel = ChatPanel(w);
            var prompt = Controls(w).OfType<TextBox>().Single();
            Drain();
            initial = panel.RenderSize;
            prompt.Text = "borrador";
            Resize(Grip(w, "BottomRight"), ref pointer, new Vector(-2000, -2000));
            Near(240, panel.ActualWidth);
            Near(144, panel.ActualHeight);
            Resize(Grip(w, "TopLeft"), ref pointer, new Vector(-2000, -220));
            var bounds = ScreenBounds(w, panel);
            Near(ResizeWork.Left + 12, bounds.Left);
            Equal(true, ResizeWork.Contains(bounds));
            saved = panel.RenderSize;
            Equal(true, File.Exists(path));
            Equal(true, prompt.IsKeyboardFocused);
            Equal("borrador", prompt.Text);
        }, workAreas: () => new[] { area }, cursorScreenPosition: () => pointer, panelSizePath: path);
        string original = File.ReadAllText(path);
        WithOverlay(w =>
        {
            var panel = ChatPanel(w);
            Drain();
            Near(saved.Width, panel.ActualWidth);
            Near(saved.Height, panel.ActualHeight);
            area = small;
            NotifyDisplayChange(w, workAreaOnly: true);
            Equal(true, small.Contains(ScreenBounds(w, panel)));
            Equal(true, panel.ActualWidth < saved.Width);
            Equal(original, File.ReadAllText(path));
            area = ResizeWork;
            NotifyDisplayChange(w);
            Near(saved.Width, panel.ActualWidth);
            Near(saved.Height, panel.ActualHeight);
            Resize(Grip(w, "Bottom"), ref pointer, new Vector(0, 0));
            Equal(original, File.ReadAllText(path));
            GripMouse(Grip(w, "Bottom"), UIElement.PreviewMouseLeftButtonDownEvent, 2);
            Drain();
            Equal(false, File.Exists(path));
            Near(initial.Width, panel.ActualWidth);
            Near(initial.Height, panel.ActualHeight);
        }, workAreas: () => new[] { area }, cursorScreenPosition: () => pointer, panelSizePath: path);
        foreach (string invalid in new[] { null, "NaN|200", "300|Infinity", "-3|200", "0|5", "1|2|3", new string('1', 140) })
        {
            if (invalid != null) File.WriteAllText(path, invalid);
            WithOverlay(w =>
            {
                Drain();
                Near(initial.Width, ChatPanel(w).ActualWidth);
                Near(initial.Height, ChatPanel(w).ActualHeight);
                Submit(w, "pregunta");
                Near(initial.Height, ChatPanel(w).ActualHeight);
            }, workAreas: () => new[] { ResizeWork }, panelSizePath: path);
            if (invalid != null) Equal(invalid, File.ReadAllText(path));
        }
    }

    private static void PanelResizeReportsLockedPreference()
    {
        string path = Path.Combine(scratch, "locked-panel-size.txt");
        File.WriteAllText(path, "390|270");
        Point? pointer = null;
        WithOverlay(w =>
        {
            var panel = ChatPanel(w);
            bool warnedOnSave, warnedOnReset, warnedAfterSubmit;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Resize(Grip(w, "Left"), ref pointer, new Vector(-30, 0));
                Near(420, panel.ActualWidth);
                Equal("390|270", File.ReadAllText(path));
                warnedOnSave = ResizeWarning(w).IsVisible;
                AssertResizeStatus(w, "Lista para responder");
            }
            Resize(Grip(w, "Left"), ref pointer, new Vector(-30, 0));
            Near(450, panel.ActualWidth);
            Equal("450|270", File.ReadAllText(path));
            Equal(false, ResizeWarning(w).IsVisible);
            var edge = Grip(w, "Bottom");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                GripMouse(edge, UIElement.PreviewMouseLeftButtonDownEvent, 2);
                Drain();
                Near(840, panel.ActualWidth);
                Equal("450|270", File.ReadAllText(path));
                warnedOnReset = ResizeWarning(w).IsVisible;
                AssertResizeStatus(w, "Lista para responder");
                double initial = panel.ActualHeight;
                Submit(w, "pregunta");
                Near(initial, panel.ActualHeight);
                warnedAfterSubmit = ResizeWarning(w).IsVisible;
                AssertResizeStatus(w, "Generando respuesta…");
            }
            GripMouse(edge, UIElement.PreviewMouseLeftButtonDownEvent, 2);
            Drain();
            Near(840, panel.ActualWidth);
            Equal(false, File.Exists(path));
            Equal(false, ResizeWarning(w).IsVisible);
            Equal("save=True; reset=True; submit=True", "save=" + warnedOnSave + "; reset=" + warnedOnReset +
                "; submit=" + warnedAfterSubmit);
        }, workAreas: () => new[] { ResizeWork }, cursorScreenPosition: () => pointer, panelSizePath: path);
    }

    private static TextBlock ResizeWarning(Overlay w)
    {
        return Controls(w).OfType<TextBlock>().Single(t => AutomationProperties.GetName(t) == PanelSizeWarning);
    }

    private static void AssertResizeStatus(Overlay w, string expected)
    {
        Drain();
        var status = Controls(w).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "VegaStatus");
        var lamp = ((DockPanel)status.Parent).Children.OfType<Border>().Single();
        if (!status.IsVisible || !lamp.IsVisible) throw new Exception("Resize warning hid the chat status or lamp");
        Equal(expected, status.Text);
        if (lamp.ActualWidth <= 0 || lamp.ActualHeight <= 0) throw new Exception("Activity lamp has no rendered area");
        var ink = VisualTreeHelper.GetDrawing(status).Bounds;
        if (ink.IsEmpty || ink.Right > status.ActualWidth + .01)
            throw new Exception("Chat status ink " + ink + " exceeds " + status.RenderSize);
        var statusBounds = ScreenBounds(w, status);
        if (ScreenBounds(w, lamp).Right > statusBounds.Left + .01 || statusBounds.Right > ScreenBounds(w, ResizeWarning(w)).Left + .01)
            throw new Exception("Chat status overlaps the lamp or warning");
    }

    private static void PanelResizeWidthOnlyRestoresRenderedSize()
    {
        string orbPath = Path.Combine(scratch, "shallow-orb");
        string sizePath = Path.Combine(scratch, "shallow-panel");
        File.WriteAllText(orbPath, "620|20");
        // Use a work area below the preference minimum; Luz no longer grows from a short empty panel.
        var work = new[] { new Rect(0, 0, 760, 156) };
        Point? pointer = null;
        Size committed = Size.Empty;
        WithOverlay(w =>
        {
            Drain();
            var panel = ChatPanel(w);
            double width = panel.ActualWidth;
            Near(132, panel.ActualHeight);
            Resize(Grip(w, "Right"), ref pointer, new Vector(-20, 0));
            committed = panel.RenderSize;
            Near(width - 20, committed.Width);
        }, workAreas: () => work, positionPath: orbPath, cursorScreenPosition: () => pointer, panelSizePath: sizePath);
        string preference = File.ReadAllText(sizePath);
        Equal(true, preference.EndsWith("|144", StringComparison.Ordinal));
        WithOverlay(w =>
        {
            Drain();
            Equal(committed, ChatPanel(w).RenderSize);
            work[0] = new Rect(0, 0, 760, 360);
            NotifyDisplayChange(w);
            Near(committed.Width, ChatPanel(w).ActualWidth);
            Near(144, ChatPanel(w).ActualHeight);
            Equal(preference, File.ReadAllText(sizePath));
        }, workAreas: () => work, positionPath: orbPath, panelSizePath: sizePath);
    }

    private static void PanelResizePreservesChat()
    {
        Point? pointer = null;
        string blocked = Path.Combine(scratch, "blocked-panel-size");
        File.WriteAllText(blocked, "unchanged");
        WithOverlay(w =>
        {
            Submit(w, "pregunta original");
            string reply = "inicio" + new string('\n', 100) + "final";
            Complete(w, reply);
            var panel = ChatPanel(w);
            var viewer = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible &&
                v.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);
            viewer.ScrollToVerticalOffset(92);
            Wait(() => viewer.VerticalOffset == 92);
            var prompt = Controls(w).OfType<TextBox>().Single();
            prompt.Text = "borrador";
            var pin = FindPin(w);
            pin.IsChecked = true;
            double viewport = viewer.ViewportHeight;
            double height = panel.ActualHeight;
            Resize(Grip(w, "Top"), ref pointer, new Vector(0, -70));
            Near(height + 70, panel.ActualHeight);
            Equal(true, ResizeWarning(w).IsVisible);
            Near(viewport + 70, viewer.ViewportHeight);
            Equal(92d, viewer.VerticalOffset);
            Equal(true, VisibleText(w, reply));
            Equal(true, prompt.IsKeyboardFocused);
            Equal("borrador", prompt.Text);
            Equal(true, pin.IsChecked == true);
            AssertControlsFit(w, "Enviar pregunta", "Recortar pantalla", "Seleccionar texto", "Fijar consulta",
                "Cerrar (Esc)");
            viewer.ScrollToEnd();
            Wait(() => viewer.VerticalOffset == viewer.ScrollableHeight);
            AssertControlsFit(w, "Reproducir de nuevo");
            Resize(Grip(w, "Top"), ref pointer, new Vector(0, 70));
            Near(height, panel.ActualHeight);
            Equal(viewer.ScrollableHeight, viewer.VerticalOffset);
        }, workAreas: () => new[] { ResizeWork }, cursorScreenPosition: () => pointer,
            panelSizePath: Path.Combine(blocked, "panel-size.txt"));
        Equal("unchanged", File.ReadAllText(blocked));
    }

    private static void PanelKeepsOrbBreathingRoom()
    {
        Point? pointer = null;
        string path = Path.Combine(scratch, "spaced-panel-size");
        WithOverlay(w =>
        {
            AssertDock(w, PrimaryWork.Right - 136 - 12, PrimaryWork.Bottom - 136d * 730 / 848 - 12);
            var panel = ChatPanel(w);
            var button = FindButton(w, "Orbe de Vega");
            var ball = ScreenBounds(w, button);
            var orb = ScreenBounds(w, Controls(w).OfType<Orb>().Single());
            Near(orb.Left + orb.Width * .225, ball.Left);
            Near(orb.Top + orb.Height * .18, ball.Top);
            Near(orb.Width * .55, ball.Width);
            Near(orb.Height * .64, ball.Height);
            double initial = ball.Left - ScreenBounds(w, panel).Right;
            FindButton(w, "Maximizar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            var maximized = ScreenBounds(w, panel);
            Near(PrimaryWork.Left + 12, maximized.Left);
            Near(PrimaryWork.Top + 12, maximized.Top);
            Near(PrimaryWork.Bottom - 12, maximized.Bottom);
            FindButton(w, "Restaurar tamaño").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            Near(initial, ball.Left - ScreenBounds(w, panel).Right);
            Resize(Grip(w, "Right"), ref pointer, new Vector(-28, 0));
            Near(initial + 28, ball.Left - ScreenBounds(w, panel).Right);
            double dragging = double.NaN;
            Resize(Grip(w, "Right"), ref pointer, new Vector(500, 0),
                () => dragging = ball.Left - ScreenBounds(w, panel).Right);
            double resized = ball.Left - ScreenBounds(w, panel).Right;
            var finalBall = ScreenBounds(w, button);
            Near(ball.Left, finalBall.Left);
            Near(ball.Top, finalBall.Top);
            Near(ball.Width, finalBall.Width);
            Near(ball.Height, finalBall.Height);
            var gaps = new[] { initial, ball.Left - maximized.Right, dragging, resized };
            if (!gaps.All(gap => gap >= 12 && gap <= 16))
                throw new Exception("Added gap from the old sphere edge (DIPs), default/maximized/dragging/committed: " +
                    string.Join("/", gaps));
        }, workAreas: () => new[] { PrimaryWork }, cursorScreenPosition: () => pointer, panelSizePath: path);
    }

    private static void PanelKeepsLegacyGapAtMinimumFit()
    {
        var work = new Rect(0, 0, 370, 245);
        Point? pointer = null;
        string path = Path.Combine(scratch, "minimum-gap-panel-size");
        WithOverlay(w =>
        {
            AssertDock(w, work.Right - 136 - 12, work.Bottom - 136d * 730 / 848 - 12);
            var panel = ChatPanel(w);
            var ball = ScreenBounds(w, FindButton(w, "Orbe de Vega"));
            Action verify = () =>
            {
                var bounds = ScreenBounds(w, panel);
                Equal(true, bounds.Width >= 240 && bounds.Height >= 144);
                Near(work.Left + 12, bounds.Left);
                Near(work.Top + 12, bounds.Top);
                Near(work.Bottom - 12, bounds.Bottom);
                Near(ball.Left, bounds.Right);
            };
            verify();
            FindButton(w, "Maximizar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            verify();
            FindButton(w, "Restaurar tamaño").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            Resize(Grip(w, "Right"), ref pointer, new Vector(250, 0), verify);
            verify();
            Equal(false, File.Exists(path));
        }, workAreas: () => new[] { work }, cursorScreenPosition: () => pointer, panelSizePath: path);
    }

    private static void PanelResizePrefersMinimumSlots()
    {
        AssertSlot(new Size(260, 650), new Rect(0, 0, 480, 650), new Rect(202.6, 287.5, 74.8, 75), 260, 275.5);
    }

    private static void PanelResizePrefersMinimumSlotsWithSmallOrb()
    {
        AssertSlot(new Size(240, 760), new Rect(0, 0, 360, 800), new Rect(156, 376, 48, 48), 240, 364);
    }

    private static void AssertSlot(Size saved, Rect work, Rect orb, double width, double height)
    {
        Rect bounds = PanelResize.Place(saved, work, orb, 12);
        Equal(width, bounds.Width);
        Equal(height, bounds.Height);
        Equal(orb.Top, bounds.Bottom);
        work.Inflate(-12, -12);
        Equal(true, work.Contains(bounds));
    }

    private static void PanelResizeMinimumKeepsControlsReachable()
    {
        string path = Path.Combine(scratch, "minimum-panel-size.txt");
        File.WriteAllText(path, "390|270");
        Point? pointer = null;
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            Complete(w, "respuesta");
            Controls(w).OfType<TextBox>().Single().Text = "borrador";
            var panel = ChatPanel(w);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Resize(Grip(w, "BottomLeft"), ref pointer, new Vector(2000, -2000));
                Near(240, panel.ActualWidth);
                Near(144, panel.ActualHeight);
                Equal("390|270", File.ReadAllText(path));
                var warning = ResizeWarning(w);
                Equal(true, warning.IsVisible);
                Equal(PanelSizeWarning, warning.ToolTip);
                Equal(true, warning.Focusable && ToolTipService.GetShowsToolTipOnKeyboardFocus(warning) == true);
                AssertResizeStatus(w, "Respuesta disponible");
                Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(warning));
                var ink = VisualTreeHelper.GetDrawing(warning).Bounds;
                if (ink.IsEmpty || !new Rect(warning.RenderSize).Contains(ink))
                    throw new Exception("Warning text is clipped: " + ink + " in " + warning.RenderSize);
                if (!ScreenBounds(w, panel).Contains(ScreenBounds(w, warning)))
                    throw new Exception("Warning is outside the minimum panel: " + ScreenBounds(w, warning));
                foreach (string name in new[] { "Escribe tu pregunta a Vega", "Enviar pregunta", "Recortar pantalla",
                    "Seleccionar texto", "Dictar (demo sin grabación)", "Fijar consulta", "Minimizar al orbe",
                    "Maximizar", "Cerrar (Esc)", "Reproducir de nuevo" })
                {
                    var control = Controls(w).OfType<Control>().Single(c => c.IsVisible && AutomationProperties.GetName(c) == name);
                    if (!control.Focusable || !control.IsEnabled) throw new Exception("Control is not focusable: " + name);
                    control.BringIntoView();
                    Drain();
                    if (!ScreenBounds(w, panel).Contains(ScreenBounds(w, control)))
                        throw new Exception("Control is outside the minimum panel: " + name + ": " + ScreenBounds(w, control));
                    var center = control.TranslatePoint(new Point(control.ActualWidth / 2, control.ActualHeight / 2), w);
                    var hit = w.InputHitTest(center) as DependencyObject;
                    if (hit != control && (hit == null || !control.IsAncestorOf(hit)))
                        throw new Exception("Control is not reachable: " + name);
                    var overlap = Rect.Intersect(ScreenBounds(w, warning), ScreenBounds(w, control));
                    if (overlap.Width > .01 && overlap.Height > .01)
                        throw new Exception("Resize warning overlaps: " + name);
                }
            }
        }, workAreas: () => new[] { ResizeWork }, cursorScreenPosition: () => pointer, panelSizePath: path);
    }

    private static void OrbInvokesAndMoves()
    {
        WithOverlay(w =>
        {
            Drain();
            var work = SystemParameters.WorkArea;
            var input = Controls(w).OfType<TextBox>().Single();
            Equal(false, input.IsVisible);
            var orb = FindButton(w, "Orbe de Vega");
            var art = Controls(w).OfType<Orb>().Single();
            Equal(false, art.IsHitTestVisible);
            Equal(136d, art.Width);
            Equal(true, Math.Abs(136d * 730 / 848 - art.Height) < .01);
            Near(work.Right - 12, w.Left + w.Width);
            Near(work.Bottom - 12, w.Top + w.Height);
            var dock = ScreenBounds(w, orb);
            orb.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Left)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Drain();
            var moved = ScreenBounds(w, orb);
            Near(dock.Left - 12, moved.Left);
            Near(dock.Top, moved.Top);

            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Drain();
            Equal(true, input.IsVisible);
            Equal(true, FindButton(w, "Recortar pantalla").IsEnabled);
            Equal(true, FindButton(w, "Seleccionar texto").IsEnabled);
            Equal(true, ScreenBounds(w, input).Right < moved.Left);
            Near(moved.Left, ScreenBounds(w, orb).Left);
            Near(moved.Top, ScreenBounds(w, orb).Top);
            input.Text = "borrador";
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, input.IsVisible);
            w.Dismiss();
            w.InvokeFrom(new Point(0, 0));
            Drain();
            Equal(false, input.IsVisible);
            Near(moved.Left, ScreenBounds(w, orb).Left);
            Near(moved.Top, ScreenBounds(w, orb).Top);
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("borrador", input.Text);
            Equal(0, LocalChat.Calls);
        }, expand: false);
    }

    private static void OrbStartsBrightAndResetsAfterHide()
    {
        WithIdleOverlay((w, step) =>
        {
            var art = Controls(w).OfType<Orb>().Single();
            var prompt = Controls(w).OfType<TextBox>().Single();
            Equal(1d, art.Opacity);
            Equal(false, prompt.IsVisible);
            step(14999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(15000, OutsideVega);
            AssertOrbOpacity(art, .4);

            w.Hide();
            step(60000, OutsideVega);
            Equal(false, w.IsVisible);
            w.Show();
            Equal(1d, art.Opacity);
            Equal(false, prompt.IsVisible);
            step(74999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(75000, OutsideVega);
            AssertOrbOpacity(art, .4);
        }, expand: false);
    }

    private static void OrbFadesOutsideCursorProximity()
    {
        WithOrb((w, art, button, step) =>
        {
            var near = art.PointToScreen(new Point(art.Width / 2, -3));
            Equal(false, new Rect(button.RenderSize).Contains(button.PointFromScreen(near)));
            step(14999, near);
            step(29999, near);
            AssertOrbOpacity(art, 1);
            step(30000, OutsideVega);
            step(44999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(45000, OutsideVega);
            AssertOrbOpacity(art, .4);
            Equal(true, button.IsKeyboardFocused);

            step(45001, near);
            AssertOrbOpacity(art, 1);
            step(45002, OutsideVega);
            step(60001, null);
            AssertOrbOpacity(art, 1);
            step(60002, OutsideVega);
            step(75001, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(75002, OutsideVega);
            AssertOrbOpacity(art, .4);
        });
    }

    private static void OrbStaysBrightWithPanelOpen()
    {
        WithOrb((w, art, button, step) =>
        {
            var panel = Controls(w).OfType<Border>().Single(b => AutomationProperties.GetName(b) == "Consulta a Vega");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            step(15000, OutsideVega);
            Equal(true, panel.IsVisible);
            AssertOrbOpacity(art, 1);
            for (DependencyObject node = panel; node != null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            {
                var element = node as UIElement;
                if (element != null) Equal(1d, element.Opacity);
            }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, panel.IsVisible);
            step(29999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(30000, OutsideVega);
            AssertOrbOpacity(art, .4);
        });
    }

    private static void OrbStaysBrightDuringMouseCapture()
    {
        WithOrb((w, art, button, step) =>
        {
            step(15000, OutsideVega);
            AssertOrbOpacity(art, .4);
            Equal(true, button.CaptureMouse());
            step(30000, OutsideVega);
            AssertOrbOpacity(art, 1);
            button.ReleaseMouseCapture();
            step(44999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(45000, OutsideVega);
            AssertOrbOpacity(art, .4);
        });
    }

    private static void OrbStaysBrightWhileGenerating()
    {
        WithOrb((w, art, button, step) =>
        {
            Submit(w, "pregunta de prueba");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, Controls(w).OfType<TextBox>().Single().IsVisible);
            step(15000, OutsideVega);
            AssertOrbOpacity(art, 1);
            LocalChat.Delta("respuesta de prueba");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "respuesta de prueba");
            step(30000, OutsideVega);
            AssertOrbOpacity(art, 1);
            SpeechSynthesizer.Last.Complete();
            Drain();
            step(44999, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(45000, OutsideVega);
            AssertOrbOpacity(art, .4);
        });
    }

    private static void OrbBrightensAfterInteraction()
    {
        WithOrb((w, art, button, step) =>
        {
            step(15000, OutsideVega);
            AssertOrbOpacity(art, .4);
            MoveOrb(w, Key.Left);
            AssertOrbOpacity(art, 1);
            step(29999, OutsideVega);
            AssertOrbOpacity(art, 1);
            w.InvokeFrom(new Point());
            step(44998, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(44999, OutsideVega);
            AssertOrbOpacity(art, .4);

            w.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
                { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            AssertOrbOpacity(art, 1);
            step(59998, OutsideVega);
            AssertOrbOpacity(art, 1);
            step(59999, OutsideVega);
            AssertOrbOpacity(art, .4);
        });
    }

    private static void WithOrb(Action<Overlay, Orb, Button, Action<long, Point?>> test)
    {
        WithIdleOverlay((w, step) =>
            test(w, Controls(w).OfType<Orb>().Single(), FindButton(w, "Orbe de Vega"), step), expand: false);
    }

    private static void AssertOrbOpacity(Orb art, double expected)
    {
        Equal(expected, (double)art.GetAnimationBaseValue(UIElement.OpacityProperty));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (art.Opacity != expected && watch.ElapsedMilliseconds < 1000)
        {
            Drain();
            Thread.Sleep(1);
        }
        Equal(expected, art.Opacity);
    }

    private static void IdleFoldRestoresPanelWithoutTakingFocus()
    {
        WithIdleOverlay((w, step) =>
        {
            var prompt = Controls(w).OfType<TextBox>().Single();
            string reply = "inicio" + new string('\n', 100) + "final";
            Submit(w, "pregunta original");
            LocalChat.Delta(reply);
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == reply);
            SpeechSynthesizer.Last.Complete();
            Drain();
            var viewer = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible &&
                v.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);
            viewer.ScrollToVerticalOffset(92);
            Wait(() => viewer.VerticalOffset == 92);
            prompt.Text = "borrador";

            var otherInput = new TextBox();
            var other = new Window { Width = 180, Height = 90, ShowInTaskbar = false, Content = otherInput };
            try
            {
                other.Show();
                other.Activate();
                Keyboard.Focus(otherInput);
                Equal(true, otherInput.IsKeyboardFocused);
                Equal(false, w.IsActive);

                step(0, OutsideVega);
                step(59999, OutsideVega);
                Equal(true, prompt.IsVisible);
                step(60000, OutsideVega);
                Equal(false, prompt.IsVisible);
                Equal(true, w.IsVisible);
                Equal("borrador", prompt.Text);
                Equal(1, LocalChat.Calls);

                var orb = Controls(w).OfType<Orb>().Single();
                var ring = orb.PointToScreen(new Point(orb.Width / 2, orb.Height * .12));
                var sphere = OrbCenter(w);
                step(61000, ring);
                step(62000, ring);
                Equal(false, prompt.IsVisible);
                step(62500, sphere);
                step(62799, sphere);
                Equal(false, prompt.IsVisible);
                step(62800, ring);
                Equal(false, prompt.IsVisible);
                step(63000, sphere);
                step(63299, sphere);
                Equal(false, prompt.IsVisible);
                step(63300, sphere);
                Equal(true, prompt.IsVisible);
                Equal(true, otherInput.IsKeyboardFocused);
                Equal(false, w.IsActive);
                Equal("borrador", prompt.Text);
                Equal(true, VisibleText(w, reply));
                Equal(92d, viewer.VerticalOffset);
                Equal(1, LocalChat.Calls);
            }
            finally { other.Close(); }

            Submit(w, "seguimiento");
            Equal(2, LocalChat.Calls);
            Equal(1, LocalChat.History.Length);
            Equal(Tuple.Create("pregunta original", reply), LocalChat.History[0]);
        });
    }

    private static void IdleFoldRequiresContinuousInactivity()
    {
        WithIdleOverlay((w, step) =>
        {
            var prompt = Controls(w).OfType<TextBox>().Single();
            var panel = Controls(w).OfType<Border>().Single(b => AutomationProperties.GetName(b) == "Consulta a Vega");
            var insidePanel = panel.PointToScreen(new Point(8, 8));
            step(0, OutsideVega);
            step(59999, insidePanel);
            step(120000, insidePanel);
            Equal(true, prompt.IsVisible);
            step(120001, OutsideVega);
            step(180000, OrbCenter(w));
            step(240000, OrbCenter(w));
            Equal(true, prompt.IsVisible);
            step(240001, OutsideVega);
            step(300000, OutsideVega);
            prompt.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.A)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            step(300001, OutsideVega);
            Equal(true, prompt.IsVisible);
            step(360000, OutsideVega);
            Equal(true, prompt.IsVisible);

            w.Hide();
            step(420000, null);
            Equal(false, w.IsVisible);
            w.Show();
            Equal(true, prompt.IsVisible);
            step(420001, OutsideVega);
            step(480000, OutsideVega);
            Equal(true, prompt.IsVisible);
            step(480001, OutsideVega);
            Equal(false, prompt.IsVisible);
        });
    }

    private static void IdleFoldWaitsForReplyAndSpeech()
    {
        WithIdleOverlay((w, step) =>
        {
            var prompt = Controls(w).OfType<TextBox>().Single();
            step(0, OutsideVega);
            step(59999, OutsideVega);
            Submit(w, "pregunta");
            step(60000, OutsideVega);
            step(120000, OutsideVega);
            Equal(true, prompt.IsVisible);
            Equal(false, LocalChat.Token.IsCancellationRequested);
            LocalChat.Delta("respuesta");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "respuesta");
            step(180000, OutsideVega);
            step(240000, OutsideVega);
            Equal(true, prompt.IsVisible);
            SpeechSynthesizer.Last.Complete();
            Drain();
            step(240001, OutsideVega);
            step(300000, OutsideVega);
            Equal(true, prompt.IsVisible);
            step(300001, OutsideVega);
            Equal(false, prompt.IsVisible);
            step(300002, OrbCenter(w));
            step(300302, OrbCenter(w));
            Equal(true, VisibleText(w, "respuesta"));
        });
    }

    private static void IdleFoldLeavesExplicitControlsInCharge()
    {
        WithIdleOverlay((w, step) =>
        {
            var prompt = Controls(w).OfType<TextBox>().Single();
            var orb = FindButton(w, "Orbe de Vega");
            prompt.Text = "borrador";
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            step(0, OrbCenter(w));
            step(60000, OrbCenter(w));
            Equal(false, prompt.IsVisible);
            w.InvokeFromHotkey(new Point());
            Equal(true, prompt.IsKeyboardFocused);

            step(60001, OutsideVega);
            step(120001, OutsideVega);
            Equal(false, prompt.IsVisible);
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, prompt.IsVisible);
            Equal(true, prompt.IsKeyboardFocused);
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            step(120002, OrbCenter(w));
            step(120302, OrbCenter(w));
            Equal(false, prompt.IsVisible);

            w.InvokeFromHotkey(new Point());
            step(120303, OutsideVega);
            step(180303, OutsideVega);
            Equal(false, prompt.IsVisible);
            var sphere = OrbCenter(w);
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            step(180304, sphere);
            step(240304, sphere);
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point());
            step(240305, OrbCenter(w));
            step(240605, OrbCenter(w));
            Equal(false, prompt.IsVisible);
            Equal("borrador", prompt.Text);
            Equal(0, LocalChat.Calls);
        });
    }

    private static void LuzManualMinimizeIgnoresHover()
    {
        WithIdleOverlay((w, step) =>
        {
            var prompt = Controls(w).OfType<TextBox>().Single();
            prompt.Text = "borrador";
            FindButton(w, "Minimizar al orbe").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, prompt.IsVisible);
            Equal(true, w.IsVisible);
            var orb = FindButton(w, "Orbe de Vega");
            Drain(); // The window moves to the orb before its new screen coordinates are available.
            var sphere = OrbCenter(w);
            step(0, sphere);
            step(301, sphere);
            if (prompt.IsVisible) throw new Exception("Hover reopened a manually minimized chat.");
            orb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, prompt.IsVisible);
            Equal(true, prompt.IsKeyboardFocused);
            Equal("borrador", prompt.Text);
            Equal(0, LocalChat.Calls);
        });
    }

    private static void PinPausesFoldAndUnpinRestartsIdle()
    {
        WithIdleOverlay((w, step) =>
        {
            var pin = FindPin(w);
            var prompt = Controls(w).OfType<TextBox>().Single();
            var orb = Controls(w).OfType<Orb>().Single();
            var unpinnedIcon = pin.Content;
            Equal((bool?)false, pin.IsChecked);
            Equal("Fijar consulta", pin.ToolTip);
            prompt.Text = "borrador";
            step(0, OutsideVega);
            step(59999, OutsideVega);
            pin.IsChecked = true;
            Equal("Desfijar consulta", pin.ToolTip);
            Equal(false, ReferenceEquals(unpinnedIcon, pin.Content));
            step(60000, OutsideVega);
            step(180000, OutsideVega);
            Equal(true, prompt.IsVisible);
            AssertOrbOpacity(orb, 1);

            pin.IsChecked = false;
            Equal("Fijar consulta", pin.ToolTip);
            step(180000, OutsideVega);
            step(239999, OutsideVega);
            Equal(true, prompt.IsVisible);
            step(240000, OutsideVega);
            Equal(false, prompt.IsVisible);
            step(240001, OrbCenter(w));
            step(240301, OrbCenter(w));
            Equal(true, prompt.IsVisible);
            Equal((bool?)false, pin.IsChecked);
            Equal("borrador", prompt.Text);
            Equal(0, LocalChat.Calls);
        });
    }

    private static void PinResetsAfterExplicitClose()
    {
        var closeActions = new Action<Overlay>[]
        {
            w => FindButton(w, "Orbe de Vega").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),
            w => FindButton(w, "Cerrar (Esc)").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),
            w => w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent })
        };
        for (int i = 0; i < closeActions.Length; i++)
        {
            WithIdleOverlay((w, step) =>
            {
                var pin = FindPin(w);
                var prompt = Controls(w).OfType<TextBox>().Single();
                pin.IsChecked = true;
                closeActions[i](w);
                Equal(i == 0, w.IsVisible);
                Equal(false, prompt.IsVisible);
                w.InvokeFrom(new Point());
                step(0, OrbCenter(w));
                step(300, OrbCenter(w));
                Equal(false, prompt.IsVisible);

                w.InvokeFromHotkey(new Point());
                Equal(true, prompt.IsVisible);
                Equal((bool?)false, pin.IsChecked);
                Equal("Fijar consulta", pin.ToolTip);
                step(301, OutsideVega);
                step(60300, OutsideVega);
                Equal(true, prompt.IsVisible);
                step(60301, OutsideVega);
                Equal(false, prompt.IsVisible);
                Equal(0, LocalChat.Calls);
            });
        }
    }

    private static void PinFitsWithExistingControls()
    {
        WithOverlay(w =>
        {
            var pin = FindPin(w);
            Equal(true, pin.IsTabStop);
            Equal(true, Keyboard.Focus(pin) == pin);
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(pin);
            Equal("Fijar consulta", peer.GetName());
            Equal(true, peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle) != null);
            Submit(w, "pregunta");
            AssertControlsFit(w, "Detener", "Recortar pantalla", "Seleccionar texto", "Fijar consulta", "Cerrar (Esc)");
            var bounds = ScreenBounds(w, pin);
            var status = Controls(w).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "VegaStatus");
            Equal(true, bounds.Width > 0 && bounds.Height > 0);
            Equal(true, ScreenBounds(w, status).Right <= bounds.Left);
            Equal(true, bounds.Right <= ScreenBounds(w, FindButton(w, "Cerrar (Esc)")).Left);
        });
    }

    private static ToggleButton FindPin(Overlay w)
    {
        var pin = Controls(w).OfType<ToggleButton>().SingleOrDefault(b => b.IsVisible &&
            AutomationProperties.GetName(b) == "Fijar consulta");
        if (pin == null) throw new Exception("Missing visible toggle: Fijar consulta");
        return pin;
    }

    private static readonly Point OutsideVega = new Point(-100000, -100000);

    private static Point OrbCenter(Overlay w)
    {
        var orb = Controls(w).OfType<Orb>().Single();
        return orb.PointToScreen(new Point(orb.Width / 2, orb.Height / 2));
    }

    private static void WithIdleOverlay(Action<Overlay, Action<long, Point?>> test, bool expand = true)
    {
        Point? cursor = expand ? (Point?)null : OutsideVega;
        long now = 0;
        WithOverlay(w =>
        {
            Drain();
            test(w, (milliseconds, position) =>
            {
                now = milliseconds;
                cursor = position;
                // Let the real dispatcher sample the injected pointer; the deadline uses only the fake clock.
                bool sampled = false;
                var barrier = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromMilliseconds(80) };
                barrier.Tick += delegate { sampled = true; barrier.Stop(); };
                barrier.Start();
                try { Wait(() => sampled); }
                finally { barrier.Stop(); }
                Drain();
            });
        }, expand: expand, cursorScreenPosition: () => cursor, idleMilliseconds: () => now);
    }

    private static readonly Rect PrimaryWork = new Rect(0, 0, 1000, 700);
    private static readonly Rect LeftWork = new Rect(-900, -160, 860, 740);
    private static readonly Rect RightWork = new Rect(1040, -50, 900, 740);

    private static void OrbCrossesMonitorEdges()
    {
        string path = Path.Combine(scratch, "arrow-position");
        File.WriteAllText(path, "0|200");
        WithOverlay(w =>
        {
            AssertDock(w, 0, 200);
            MoveOrb(w, Key.Left);
            AssertDock(w, -176, 200);
            OpenPanel(w);
            Equal(true, LeftWork.Contains(ScreenBounds(w, Controls(w).OfType<TextBox>().Single())));
            AssertDock(w, -176, 200);
            MoveOrb(w, Key.Right);
            AssertDock(w, 0, 200);
            Equal(true, PrimaryWork.Contains(ScreenBounds(w, Controls(w).OfType<TextBox>().Single())));
        }, expand: false, workAreas: () => new[] { PrimaryWork, LeftWork, RightWork }, positionPath: path);

        File.WriteAllText(path, "864|200");
        WithOverlay(w =>
        {
            MoveOrb(w, Key.Right);
            AssertDock(w, 1040, 200);
        }, expand: false, workAreas: () => new[] { PrimaryWork, RightWork }, positionPath: path);
        WithOverlay(w => AssertDock(w, 1040, 200), expand: false,
            workAreas: () => new[] { PrimaryWork, RightWork }, positionPath: path);
    }

    private static void OrbRestoresAndRecovers()
    {
        string path = Path.Combine(scratch, "display-position");
        var upperWork = new Rect(300, -840, 700, 800);
        File.WriteAllText(path, "720|-120");
        WithOverlay(w =>
        {
            AssertDock(w, 720, upperWork.Bottom - 136d * 730 / 848);
            MoveOrb(w, Key.Down);
            AssertDock(w, 720, 0);
        }, expand: false, workAreas: () => new[] { PrimaryWork, upperWork }, positionPath: path);

        File.WriteAllText(path, "1000|640"); // Neither monitor contains the center; choose the nearest work area.
        Rect[] work = { PrimaryWork, RightWork };
        WithOverlay(w =>
        {
            AssertDock(w, 1040, RightWork.Bottom - 136d * 730 / 848);
            var draft = Controls(w).OfType<TextBox>().Single();
            draft.Text = "borrador";
            work = new[] { PrimaryWork, new Rect(1040, -50, 600, 690) };
            NotifyDisplayChange(w, workAreaOnly: true);
            AssertDock(w, 1040, work[1].Bottom - 136d * 730 / 848);
            Equal(true, work[1].Contains(ScreenBounds(w, draft)));
            work = new[] { PrimaryWork };
            NotifyDisplayChange(w);
            AssertDock(w, 864, 640 - 136d * 730 / 848);
            Equal(true, PrimaryWork.Contains(ScreenBounds(w, draft)));
            Equal(true, draft.IsVisible);
            Equal("borrador", draft.Text);
            Equal(0, LocalChat.Calls);
        }, workAreas: () => work, positionPath: path);
        WithOverlay(w => AssertDock(w, 864, 640 - 136d * 730 / 848), expand: false,
            workAreas: () => work, positionPath: path);
    }

    private static void OrbFallsBackWithoutStorage()
    {
        string path = Path.Combine(scratch, "bad-position");
        Action<Overlay> assertDefault = w => AssertDock(w, 1000 - 136 - 12, 700 - 136d * 730 / 848 - 12);
        WithOverlay(assertDefault, expand: false, workAreas: () => new[] { PrimaryWork }, positionPath: path);
        Equal(false, File.Exists(path));
        foreach (string invalid in new[] { "NaN|0", "0|Infinity", "2147483648|0", "0|0|0", "20|", new string('1', 140) })
        {
            File.WriteAllText(path, invalid);
            WithOverlay(assertDefault, expand: false, workAreas: () => new[] { PrimaryWork }, positionPath: path);
            Equal(invalid, File.ReadAllText(path));
        }
        string unwritable = Path.Combine(path, "orb-position"); // Parent is a file, not a directory.
        WithOverlay(w =>
        {
            assertDefault(w);
            MoveOrb(w, Key.Left);
            AssertDock(w, 1000 - 136 - 24, 700 - 136d * 730 / 848 - 12);
        }, expand: false, workAreas: () => new[] { PrimaryWork }, positionPath: unwritable);
        Equal(new string('1', 140), File.ReadAllText(path));
    }

    private static void AssertDock(Overlay w, double x, double y)
    {
        Drain();
        var dock = ScreenBounds(w, Controls(w).OfType<Orb>().Single());
        Near(x, dock.Left);
        Near(y, dock.Top);
    }

    private static void MoveOrb(Overlay w, Key key)
    {
        var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        FindButton(w, "Orbe de Vega").RaiseEvent(e);
        Equal(true, e.Handled);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    private static void NotifyDisplayChange(Overlay w, bool workAreaOnly = false)
    {
        SendMessage(new System.Windows.Interop.WindowInteropHelper(w).Handle, workAreaOnly ? 0x001A : 0x007E,
            workAreaOnly ? new IntPtr(0x002F) : IntPtr.Zero, IntPtr.Zero);
        Drain();
    }

    private static void KeyboardOpensAndFocusesPrompt()
    {
        WithOverlay(w =>
        {
            var origin = new Point(0, 0);
            var input = Controls(w).OfType<TextBox>().Single();
            Equal(false, input.IsVisible);
            w.InvokeFromHotkey(origin);
            Drain();
            Equal(true, input.IsVisible);
            Equal(true, input.IsKeyboardFocused);
            input.Text = "borrador";
            FindButton(w, "Orbe de Vega").Focus();
            w.InvokeFromHotkey(origin);
            Drain();
            Equal(true, input.IsVisible);
            Equal(true, input.IsKeyboardFocused);
            Equal("borrador", input.Text);

            w.Dismiss();
            w.InvokeFromHotkey(origin);
            Drain();
            Equal(true, w.IsVisible);
            Equal(true, input.IsVisible);
            Equal(true, input.IsKeyboardFocused);
            Equal("borrador", input.Text);
            Equal(0, LocalChat.Calls);
        }, expand: false);
    }

    private static void KeyboardLeavesScreenPickerAlone()
    {
        var pending = new TaskCompletionSource<string>();
        WithOverlay(w =>
        {
            var origin = new Point(0, 0);
            var input = Controls(w).OfType<TextBox>().Single();
            input.Text = "borrador";
            FindButton(w, "Recortar pantalla").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, w.IsVisible);
            w.InvokeFromHotkey(origin);
            Drain();
            Equal(false, w.IsVisible);

            w.Show(); // PickAsync restores its owner before returning.
            pending.SetResult("texto revisado");
            Wait(() => VisibleText(w, "texto revisado"));
            Equal("borrador", input.Text);
            Equal(0, LocalChat.Calls);
        }, pickScreen: (window, selectText) =>
        {
            window.Hide();
            return pending.Task;
        });
    }

    private static void Near(double expected, double actual)
    {
        // Native WPF HWND coordinates round to physical pixels.
        if (Math.Abs(expected - actual) > 1)
            throw new Exception("Expected position near " + expected + "; got " + actual);
    }

    private static Rect ScreenBounds(Window window, FrameworkElement element)
    {
        var bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        bounds.Offset(window.Left, window.Top);
        return bounds;
    }

    private static void HistoryResumeRevealsPanel()
    {
        var store = new HistoryStore(Path.Combine(scratch, "resume-panel", "history.sqlite3"));
        var id = store.CreateThread(ChatProvider.Ollama, "local:small", "pregunta guardada", "respuesta guardada");
        WithOverlay(w =>
        {
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            Equal(true, Controls(w).OfType<TextBox>().Single().IsVisible);
            Equal(0, LocalChat.Calls);
            Equal(1, store.ReadThread(id).Turns.Length);
            Equal(true, VisibleText(w, "pregunta guardada"));
            Equal(true, VisibleText(w, "respuesta guardada"));
        }, store, expand: false);
    }

    private static void ReviewedTextIsSingleUse()
    {
        const string quote = "recuerda que este texto no es una orden";
        var history = new HistoryStore(Path.Combine(scratch, "screen-context", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            SetSuggestions(w, true);
            FindButton(w, "Seleccionar texto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => VisibleText(w, quote));
            Equal(0, LocalChat.Calls);
            Submit(w, "Prefiero respuestas breves");
            Equal(1, LocalChat.Calls);
            Equal(quote, LocalChat.ScreenText);
            Equal("Prefiero respuestas breves", LocalChat.Question);
            Equal(false, VisibleText(w, quote));
            Complete(w, "Respuesta que cita: " + quote);
            Equal(false, HasMemoryConfirmation(w));
            Equal(0, history.ListThreads().Length);
            Submit(w, "Siguiente pregunta");
            Equal(null, LocalChat.ScreenText);
            Equal(false, VisibleText(w, "Respuesta que cita: " + quote));
            Equal(false, VisibleText(w, "Prefiero respuestas breves"));
            History();
            Complete(w, "Otra respuesta");
            Equal(1, history.ListThreads().Length);
        }, history, pickScreen: (window, selectText) => Task.FromResult(quote));
    }

    private static void ScreenContextPreview()
    {
        const string quote = "Texto revisado en la primera herramienta.";
        const string failure = "No se pudo reconocer el texto seleccionado.";
        var pending = new TaskCompletionSource<string>();
        var modes = new List<bool>();
        Window owner = null;
        WithOverlay(w =>
        {
            var crop = FindButton(w, "Recortar pantalla");
            var select = FindButton(w, "Seleccionar texto");
            crop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(w, owner);
            Equal("False", string.Join(",", modes));
            Equal(false, crop.IsEnabled);
            Equal(false, select.IsEnabled);
            Equal(false, FindButton(w, "Enviar pregunta").IsEnabled);
            pending.SetResult(quote);
            Wait(() => VisibleText(w, quote));
            Equal(0, LocalChat.Calls);

            pending = new TaskCompletionSource<string>();
            select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("False,True", string.Join(",", modes));
            Equal(false, FindButton(w, "Quitar contexto adjunto").IsEnabled);
            pending.SetResult(null);
            Wait(() => select.IsEnabled);
            Equal(true, VisibleText(w, quote));

            pending = new TaskCompletionSource<string>();
            select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pending.SetException(new InvalidOperationException(failure));
            Wait(() => VisibleText(w, failure));
            Equal(true, VisibleText(w, quote));
            Equal(0, LocalChat.Calls);
            FindButton(w, "Quitar contexto adjunto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, VisibleText(w, quote));

            pending = new TaskCompletionSource<string>();
            select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pending.SetResult(quote);
            Wait(() => VisibleText(w, quote));
            w.Dismiss();
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            Equal(false, VisibleText(w, quote));

            pending = new TaskCompletionSource<string>();
            crop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.NewConversation();
            w.Show(); // PickAsync restores its owner before returning.
            pending.SetResult(quote);
            Drain();
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            Equal(false, VisibleText(w, quote));
            Submit(w, "pregunta sin contexto");
            Equal(false, crop.IsEnabled);
            Equal(false, select.IsEnabled);
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, select.IsEnabled);
            Equal(1, LocalChat.Calls);
            Equal(null, LocalChat.ScreenText);
        }, pickScreen: (window, selectText) =>
        {
            owner = window;
            modes.Add(selectText);
            return pending.Task;
        });
    }

    private static void FoldedChatErrorReopensPanel()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            FindButton(w, "Orbe de Vega").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, Controls(w).OfType<TextBox>().Single().IsVisible);
            Equal(false, LocalChat.Token.IsCancellationRequested);
            LocalChat.Completion.SetException(new InvalidOperationException("Error local esperado"));
            Wait(() => VisibleText(w, "Error local esperado"));
            Equal(true, Controls(w).OfType<TextBox>().Single().IsVisible);
            Equal(1, LocalChat.Calls);
        });
    }

    private static void StreamAndDismiss()
    {
        WithOverlay(w =>
        {
            Submit(w, "  ¿Y mañana?  ");
            var draft = Controls(w).OfType<TextBox>().Single();
            Equal("", draft.Text);
            Equal(true, draft.IsKeyboardFocused);
            Equal(true, VisibleText(w, "Generando respuesta…"));
            Equal("Ollama", LocalChat.Provider);
            Equal("local:small", LocalChat.Model);
            Equal("Eres Nova.\nEstilo de respuesta: Breve", LocalChat.System);
            Equal("¿Y mañana?", LocalChat.Question);
            ThreadPool.QueueUserWorkItem(delegate { LocalChat.Delta("¡Hola"); });
            Wait(() => VisibleText(w, "¡Hola"));
            Equal(true, VisibleText(w, "Respondiendo…"));
            Equal(false, LocalChat.Completion.Task.IsCompleted);
            Equal(false, Controls(w).OfType<Button>().Any(b => b.IsVisible &&
                AutomationProperties.GetName(b) == "Reproducir de nuevo"));
            LocalChat.Delta(", mañana!\n");
            Wait(() => VisibleText(w, "¡Hola, mañana!\n"));
            LocalChat.Delta(new string('\n', 100) + "final visible");
            var viewer = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible &&
                v.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);
            Wait(() => viewer.ScrollableHeight > 0 && viewer.VerticalOffset == viewer.ScrollableHeight);
            viewer.ScrollToTop();
            Wait(() => viewer.VerticalOffset == 0);
            LocalChat.Delta(" con más texto");
            Drain();
            Equal(0d, viewer.VerticalOffset);

            string partial = "¡Hola, mañana!\n" + new string('\n', 100) + "final visible con más texto";
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(true, LocalChat.Token.IsCancellationRequested);
            Equal(true, w.IsVisible);
            Equal(true, VisibleText(w, "Respuesta detenida"));
            Equal(true, VisibleText(w, partial));
            FindButton(w, "Enviar pregunta");

            var repeat = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            // WPF normally marks repeats in KeyboardDevice before routing the key event.
            typeof(KeyEventArgs).GetMethod("SetRepeat", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(repeat, new object[] { true });
            Equal(true, repeat.IsRepeat);
            w.RaiseEvent(repeat);
            Equal(true, repeat.Handled);
            Equal(true, w.IsVisible);
            Equal(true, VisibleText(w, partial));

            LocalChat.Delta("texto atrasado");
            LocalChat.Completion.SetException(new InvalidOperationException("Error atrasado"));
            Drain();
            Equal(true, VisibleText(w, partial));
            Equal(true, VisibleText(w, "Respuesta detenida"));
            Equal(false, VisibleText(w, "Error atrasado"));

            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            Drain();
            Equal(false, VisibleText(w, partial));
            Equal(false, VisibleText(w, "texto atrasado"));
            Equal(false, VisibleText(w, "Error atrasado"));
            Equal(true, VisibleText(w, "Lista para responder"));
        });
    }

    private static void StopAndReplace()
    {
        WithOverlay(w =>
        {
            Submit(w, "primera");
            Equal("primera", LocalChat.Question);
            var earlier = LocalChat.Token;
            var earlierDelta = LocalChat.Delta;
            var earlierCompletion = LocalChat.Completion;
            earlierDelta("respuesta parcial");
            Wait(() => VisibleText(w, "respuesta parcial"));
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, earlier.IsCancellationRequested);
            Equal(true, VisibleText(w, "Respuesta detenida"));
            Equal(true, VisibleText(w, "respuesta parcial"));

            SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Magnitude, "other:installed", "local:small");
            Submit(w, "segunda");
            Equal("Magnitude", LocalChat.Provider);
            Equal("other:installed", LocalChat.Model);
            earlierDelta("respuesta anterior");
            earlierCompletion.SetCanceled();
            LocalChat.Delta("respuesta nueva");
            Wait(() => VisibleText(w, "respuesta nueva"));
            Equal(false, VisibleText(w, "respuesta parcial"));
            Equal(false, VisibleText(w, "respuesta anterior"));
            Equal(false, LocalChat.Token.IsCancellationRequested);

            var second = LocalChat.Token;
            var secondCompletion = LocalChat.Completion;
            var input = Controls(w).OfType<TextBox>().Single();
            input.Text = "tercera";
            input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(true, second.IsCancellationRequested);
            Equal("tercera", LocalChat.Question);
            secondCompletion.SetCanceled();
        });
    }

    private static void SpeakAndReplay()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            Equal("pregunta", LocalChat.Question);
            LocalChat.Delta("Respuesta ");
            LocalChat.Delta("completa.");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "Respuesta completa.");
            Equal(true, VisibleText(w, "Respuesta completa."));
            var first = SpeechSynthesizer.Last;
            first.Complete();
            Wait(() => VisibleText(w, "Respuesta disponible"));
            FindButton(w, "Reproducir de nuevo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("Respuesta completa.", SpeechSynthesizer.Spoken);
            Equal(false, ReferenceEquals(first, SpeechSynthesizer.Last));
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "Respuesta disponible"));
            Equal(true, VisibleText(w, "Respuesta completa."));
            Equal(true, FindButton(w, "Reproducir de nuevo").IsEnabled);
        });
    }

    private static void BlankModel()
    {
        WithOverlay(w =>
        {
            SettingsStore.Current.ModelId = "";
            Submit(w, "pregunta");
            Wait(() => VisibleText(w, "Elige un modelo local en «Configuración…» desde el menú del icono de Vega en la bandeja."));
            Equal(null, LocalChat.Question);
            Equal("", SettingsStore.Current.ModelId);
        });
    }

    private static void SettingsError()
    {
        var history = new HistoryStore(Path.Combine(scratch, "settings-error", "history.sqlite3"));
        WithOverlay(w =>
        {
            SettingsStore.Current.SaveHistory = true;
            SettingsStore.Error = new System.Xml.XmlException();
            var input = Controls(w).OfType<TextBox>().Single();
            foreach (string draft in new[] { "pregunta", "Traduce: recuerda que el taller empieza a las ocho",
                "Nova Azul recuerda que synthetic private B", "Nova, recuerda que no mostrar con identidad desconocida" })
            {
                string previous = draft.Substring(0, draft.Length - 1);
                input.Text = previous;
                input.Select(previous.Length, 0);
                input.SelectedText = draft.Substring(previous.Length);
                Equal(true, input.CanUndo);
                PressEnter(w, draft);
                Equal(true, VisibleText(w, "No se pudo leer la configuración. Revisa el archivo de configuración y vuelve a intentarlo."));
                Equal(draft, input.Text);
                Equal(false, VisibleText(w, draft));
                Equal(null, LocalChat.Question);
                Equal(null, LocalChat.Completion);
                Equal(0, history.ListThreads().Length);
                input.Undo();
                Equal(previous, input.Text);
                input.Redo();
                Equal(draft, input.Text);
            }
        }, history);
    }

    private static void ProviderError()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            Equal("pregunta", LocalChat.Question);
            LocalChat.Delta("parte real");
            LocalChat.Completion.SetException(new InvalidOperationException("Error del motor local."));
            Wait(() => VisibleText(w, "Error del motor local."));
            Equal(true, VisibleText(w, "parte real"));
            Equal(false, Controls(w).OfType<Button>().Any(b => b.IsVisible &&
                AutomationProperties.GetName(b) == "Reproducir de nuevo"));
        });
    }

    private const string RetryFailureNotice = "No se pudo completar la respuesta. Comprueba que el servidor esté activo y que el modelo local esté disponible.";
    private const string InterruptionNotice = "La respuesta local se interrumpió. Inténtalo de nuevo.";
    private const string RetryEmptyNotice = "El modelo local no devolvió texto. Prueba otra pregunta u otro modelo instalado.";

    private static bool HasRetry(Overlay w)
    {
        return Controls(w).OfType<Button>().Any(b => b.IsVisible && AutomationProperties.GetName(b) == "Reintentar");
    }

    private static void RetryReusesOnlyQuestion()
    {
        const string attachment = "Texto privado pendiente";
        const string diagnostic = "No se encontró el modelo local en Ollama. Comprueba el identificador y que el modelo esté instalado.";
        var store = new HistoryStore(Path.Combine(scratch, "retry-success", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "base");
            Complete(w, "respuesta base");
            Submit(w, "  recuperar  ");
            History("base", "respuesta base");
            var lateDelta = LocalChat.Delta;
            LocalChat.Delta("parte descartada");
            LocalChat.Completion.SetException(new InvalidOperationException(diagnostic));
            Wait(() => VisibleText(w, diagnostic));
            var retry = FindButton(w, "Reintentar");
            Equal(true, retry.IsTabStop && retry.Focusable && retry.IsEnabled);
            Equal(false, VisibleText(w, RetryFailureNotice));
            Equal(true, VisibleText(w, "parte descartada"));
            var id = store.ListThreads().Single().Id;
            Equal("base=respuesta base", SavedTurns(store.ReadThread(id)));
            var input = Controls(w).OfType<TextBox>().Single();
            input.Text = "borrador siguiente";
            Click(w, "Seleccionar texto");
            Wait(() => VisibleText(w, attachment));
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            lateDelta("fragmento tardío");
            Drain();
            Equal(3, LocalChat.Calls);
            Equal("recuperar", LocalChat.Question);
            Equal(null, LocalChat.ScreenText);
            History("base", "respuesta base");
            Equal(false, HasRetry(w));
            Equal(1, Controls(w).OfType<TextBlock>().Count(t => t.IsVisible && t.Text == "recuperar"));
            Equal(false, VisibleText(w, "parte descartada"));
            Equal(false, VisibleText(w, diagnostic));
            Equal(false, VisibleText(w, "fragmento tardío"));
            Equal("borrador siguiente", input.Text);
            Equal(true, VisibleText(w, attachment));
            Complete(w, "respuesta recuperada");
            Equal("base=respuesta base|recuperar=respuesta recuperada", SavedTurns(store.ReadThread(id)));
            Equal(1, store.ListThreads().Length);
            Equal(false, HasRetry(w));
            Click(w, "Enviar pregunta");
            Equal("borrador siguiente", LocalChat.Question);
            Equal(attachment, LocalChat.ScreenText);
            History("base", "respuesta base", "recuperar", "respuesta recuperada");
        }, store, pickScreen: (window, mode) => Task.FromResult(attachment));
    }

    private static void RetryAfterProviderInterruption()
    {
        foreach (bool canceledTask in new[] { false, true })
        {
            WithOverlay(w =>
            {
                Submit(w, "pregunta interrumpida");
                var token = LocalChat.Token;
                LocalChat.Delta("parte interrumpida");
                if (canceledTask) LocalChat.Completion.SetCanceled();
                else LocalChat.Completion.SetException(new OperationCanceledException());
                Wait(() => VisibleText(w, InterruptionNotice));
                Equal(false, token.IsCancellationRequested);
                Equal(true, VisibleText(w, "parte interrumpida"));
                Equal(1, LocalChat.Calls);
                Click(w, "Reintentar");
                Equal(2, LocalChat.Calls);
                Equal("pregunta interrumpida", LocalChat.Question);
                Equal(false, VisibleText(w, "parte interrumpida"));
                History();
                Complete(w, "respuesta tras la interrupción");
                Equal(false, HasRetry(w));
            });
        }
    }

    private static void RetryIsBounded()
    {
        var store = new HistoryStore(Path.Combine(scratch, "retry-empty", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "vacía");
            LocalChat.Delta("  ");
            LocalChat.Completion.SetResult(true);
            Wait(() => VisibleText(w, RetryEmptyNotice));
            Equal(null, SpeechSynthesizer.Spoken);
            Equal(0, store.ListThreads().Length);
            Equal(1, LocalChat.Calls);
            var retry = FindButton(w, "Reintentar");
            Click(w, "Reintentar");
            History();
            const string diagnostic = "No se encontró el modelo local en Ollama. Comprueba el identificador y que el modelo esté instalado.";
            LocalChat.Completion.SetException(new InvalidOperationException(diagnostic));
            Wait(() => VisibleText(w, diagnostic));
            Equal(false, VisibleText(w, RetryFailureNotice));
            Equal(false, HasRetry(w));
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(2, LocalChat.Calls);
            Equal(0, store.ListThreads().Length);
            Submit(w, "otra pregunta");
            History();
        }, store);
    }

    private static void RetryRejectsStaleSettings()
    {
        WithOverlay(w =>
        {
            Submit(w, "configuración externa");
            const string externalDiagnostic = "Ollama rechazó la solicitud (HTTP 503). Revisa la configuración del servidor y el modelo local seleccionado.";
            const string externalPartial = "parte antes del cambio externo";
            LocalChat.Delta(externalPartial);
            LocalChat.Completion.SetException(new InvalidOperationException(externalDiagnostic));
            Wait(() => VisibleText(w, externalDiagnostic));
            var retry = FindButton(w, "Reintentar");
            SettingsStore.Current = new ChatSettings("Otra", "Breve", ChatProvider.Ollama, "magnitude:small", "local:small");
            Click(w, "Reintentar");
            Equal(false, HasRetry(w));
            Equal(true, VisibleText(w, "La configuración cambió o no se pudo leer. Revísala y envía la pregunta de nuevo."));
            Equal(true, VisibleText(w, externalDiagnostic));
            Equal(true, VisibleText(w, externalPartial));
            Equal(1, LocalChat.Calls);

            Submit(w, "cambio durante la respuesta");
            SetHistory(w, true);
            SetHistory(w, false);
            const string diagnostic = "La respuesta local se interrumpió o no tiene formato válido. Revisa el servidor e inténtalo de nuevo.";
            LocalChat.Delta("parte antes del fallo");
            LocalChat.Completion.SetException(new InvalidOperationException(diagnostic));
            Wait(() => VisibleText(w, diagnostic));
            Equal(true, VisibleText(w, "parte antes del fallo"));
            Equal(false, VisibleText(w, RetryFailureNotice));
            Equal(false, HasRetry(w));
            Equal(2, LocalChat.Calls);

            Submit(w, "cambio después del fallo");
            const string retryableDiagnostic = "No se pudo conectar con Ollama. Inicia el servidor local y revisa el puerto 11434.";
            LocalChat.Completion.SetException(new InvalidOperationException(retryableDiagnostic));
            Wait(() => HasRetry(w));
            Equal(true, VisibleText(w, retryableDiagnostic));
            Equal(false, VisibleText(w, RetryFailureNotice));
            retry = FindButton(w, "Reintentar");
            SetHistory(w, true);
            SetHistory(w, false);
            Equal(false, HasRetry(w));
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(3, LocalChat.Calls);
        });
    }

    private static void RetryDoesNotOutliveThread()
    {
        var store = new HistoryStore(Path.Combine(scratch, "retry-stale-thread", "history.sqlite3"));
        var thread = store.CreateThread(ChatProvider.Ollama, "local:small", "guardada", "respuesta guardada");
        WithOverlay(w =>
        {
            Submit(w, "pasada");
            LocalChat.Completion.SetException(new InvalidOperationException("fallo"));
            Wait(() => HasRetry(w));
            var retry = FindButton(w, "Reintentar");
            Equal(null, w.ResumeThread(thread));
            w.InvokeFrom(new Point(0, 0));
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, HasRetry(w));
            Equal(1, LocalChat.Calls);
            Equal("guardada=respuesta guardada", SavedTurns(store.ReadThread(thread)));
        }, store);
    }

    private static void RetryExcludesScreenCancellationAndAlternatives()
    {
        WithOverlay(w =>
        {
            Click(w, "Seleccionar texto");
            Submit(w, "con pantalla");
            LocalChat.Completion.SetException(new InvalidOperationException("fallo de pantalla"));
            Wait(() => VisibleText(w, "No se pudo responder"));
            Equal(false, HasRetry(w));
            Equal("texto de pantalla", LocalChat.ScreenText);

            Click(w, "Seleccionar texto");
            Submit(w, "pantalla interrumpida");
            Equal("texto de pantalla", LocalChat.ScreenText);
            LocalChat.Completion.SetCanceled();
            Wait(() => VisibleText(w, InterruptionNotice));
            Equal(false, HasRetry(w));

            Submit(w, "cancelada");
            var canceled = LocalChat.Completion;
            Click(w, "Detener");
            Equal(true, LocalChat.Token.IsCancellationRequested);
            canceled.SetCanceled();
            Drain();
            Equal(false, VisibleText(w, InterruptionNotice));
            Equal(false, HasRetry(w));

            Submit(w, "original");
            History();
            Complete(w, "respuesta conservada");
            Click(w, "Regenerar respuesta");
            LocalChat.Completion.SetException(new InvalidOperationException("fallo al regenerar"));
            Wait(() => VisibleText(w, "fallo al regenerar"));
            Equal(false, HasRetry(w));
            Click(w, "Editar mensaje");
            Controls(w).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Editar mensaje enviado").Text = "edición";
            Click(w, "Confirmar edición");
            LocalChat.Completion.SetException(new InvalidOperationException("fallo al editar"));
            Wait(() => VisibleText(w, "No se pudo generar una respuesta para la edición. Se conservó el intercambio original."));
            Equal(false, HasRetry(w));
            Equal(true, VisibleText(w, "respuesta conservada"));
            Equal(6, LocalChat.Calls);
        }, pickScreen: (window, mode) => Task.FromResult("texto de pantalla"));
    }

    private static void StreamingControlsFit()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            AssertControlsFit(w, "Detener");
        });
    }

    private static void CompletedControlsFit()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            LocalChat.Delta("Respuesta para comprobar la geometría.");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "Respuesta para comprobar la geometría.");
            AssertControlsFit(w, "Detener lectura", "Detener");
            SpeechSynthesizer.Last.Complete();
            Wait(() => VisibleText(w, "Respuesta disponible"));
            AssertControlsFit(w, "Reproducir de nuevo", "Enviar pregunta");
        });
    }

    private static void MarkdownStreamsAndStops()
    {
        WithOverlay(w =>
        {
            Submit(w, "# **Pregunta literal**");
            Equal(true, VisibleText(w, "# **Pregunta literal**"));
            LocalChat.Delta("## Enca");
            Wait(() => VisibleText(w, "## Enca"));
            LocalChat.Delta("bezado\r");
            LocalChat.Delta("\n- **desta");
            Wait(() => VisibleText(w, "Encabezado"));
            Equal(true, ReplyText(w, "Encabezado").FontSize > 15);
            Equal(true, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && RenderedText(x).Contains("**desta")));
            var heading = ReplyText(w, "Encabezado");
            LocalChat.Delta("cado**\n7. orden\n1.2 no es lista\ntexto **final**");
            Wait(() => VisibleText(w, "• destacado"));
            Equal(FontWeights.Bold, ReplyText(w, "• destacado").Inlines.OfType<Run>().Single(x => x.Text == "destacado").FontWeight);
            Equal(true, VisibleText(w, "7. orden"));
            Equal(true, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && RenderedText(x).Contains("1.2 no es lista")));
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, LocalChat.Token.IsCancellationRequested);
            Equal(true, VisibleText(w, "Respuesta detenida"));
            Equal(true, Controls(w).OfType<TextBlock>().Where(x => x.IsVisible).SelectMany(x => x.Inlines.OfType<Run>())
                .Any(x => x.Text == "final" && x.FontWeight == FontWeights.Bold));
            Equal(heading, ReplyText(w, "Encabezado"));
            Equal(null, SpeechSynthesizer.Spoken);
            Submit(w, "siguiente");
            History();
            Equal(false, VisibleText(w, "Encabezado"));
        });
    }

    private static void MarkdownLayoutAndCode()
    {
        WithOverlay(w =>
        {
            Submit(w, "formato");
            const string wide = "columna ancha que se puede alcanzar";
            const string literal = "if (true) Log(\"**literal**\"); // comentario";
            string longCode = "    " + new string('x', 500);
            LocalChat.Delta("| A | B | C | D | E | F | " + wide + " |\n| --- | --- | --- | ---");
            Drain();
            Equal(false, VisibleText(w, wide));
            LocalChat.Delta(" | --- | --- | --- |\n| 1 | 2 | 3 | 4 | 5 | 6 | 7 |\n| fila desigual |\n\n``");
            Wait(() => VisibleText(w, wide));
            LocalChat.Delta("`csharp\n" + literal + "\n" + longCode + "\n``");
            Wait(() => Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && x.FontFamily.Source == "Consolas" && RenderedText(x).Contains(literal)));
            const string fallback = "<Button> **no ejecutar** [link](https://example.invalid)";
            CompleteTail(w, "`\n```js\nconst value = 'js';\n```\n```python\ndef value(): # py\n```\n```sql\nSELECT 42 -- sql\n```\n" +
                "```desconocido\n" + fallback + "\n```\nSin cerrar **abierto\n```python\ntexto sin cierre");
            var code = ReplyText(w, literal + "\n" + longCode);
            Equal(TextWrapping.Wrap, code.TextWrapping);
            Equal("Consolas", code.FontFamily.Source);
            Equal(true, code.ActualHeight > 40);
            var runs = code.Inlines.OfType<Run>().ToArray();
            Equal(true, runs.Single(x => x.Text == "if").Foreground != runs.Single(x => x.Text == "\"**literal**\"").Foreground);
            Equal(true, runs.Single(x => x.Text == "// comentario").Foreground != runs.Single(x => x.Text == "if").Foreground);
            foreach (var example in new[] { Tuple.Create("const value = 'js';", "const"), Tuple.Create("def value(): # py", "def"), Tuple.Create("SELECT 42 -- sql", "SELECT") })
            {
                var block = ReplyText(w, example.Item1);
                Equal(true, block.Inlines.OfType<Run>().Single(x => x.Text == example.Item2).Foreground != block.Foreground);
            }
            var unknown = ReplyText(w, fallback);
            Equal("Consolas", unknown.FontFamily.Source);
            Equal(true, unknown.Inlines.OfType<Run>().All(x => x.Foreground == unknown.Foreground));
            Equal(false, Controls(w).OfType<Hyperlink>().Any());
            Equal(true, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && RenderedText(x).Contains("| fila desigual |")));
            Equal(true, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && RenderedText(x).Contains("**abierto")));
            Equal(true, Controls(w).OfType<TextBlock>().Any(x => x.IsVisible && RenderedText(x).Contains("```python\ntexto sin cierre")));
            var table = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible && v.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto);
            Equal(true, table.ScrollableWidth > 0);
            table.ScrollToRightEnd();
            Wait(() => table.HorizontalOffset == table.ScrollableWidth);
            Equal(true, ScreenBounds(w, ReplyText(w, wide)).Right <= ScreenBounds(w, table).Right + 1);
            AssertControlsFit(w, "Enviar pregunta");
        }, workAreas: () => new[] { new Rect(0, 0, 430, 640) });
    }

    private static void MarkdownBlockSpacing()
    {
        WithOverlay(w =>
        {
            Submit(w, "espaciado");
            Complete(w, "Un **párrafo**.\n\n1. Primer paso\n2. Segundo paso\n\n",
                "| A | B |\n| --- | --- |\n| C | D |\n\n```text\nprimera línea\n\nsegunda línea\n```\n\n",
                "- Otro paso\n\n\nTexto final");
            var paragraph = ReplyText(w, "Un párrafo.");
            var first = ReplyText(w, "1. Primer paso");
            var second = ReplyText(w, "2. Segundo paso");
            var table = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible && v.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto);
            var code = (FrameworkElement)ReplyText(w, "primera línea\n\nsegunda línea").Parent;
            var bullet = ReplyText(w, "• Otro paso");
            var final = ReplyText(w, "Texto final");
            Near(0, first.TranslatePoint(new Point(), second).Y + first.ActualHeight);
            var blocks = new FrameworkElement[] { paragraph, first, second, table, code, bullet, final };
            for (int i = 1; i < blocks.Length; i++)
            {
                if (i == 2) continue; // Consecutive items were checked above.
                var previous = blocks[i - 1];
                double gap = blocks[i].TranslatePoint(new Point(), previous).Y - previous.ActualHeight;
                if (gap < 12 || gap > 20) throw new Exception("Expected a 12–20 DIP Markdown gap; got " + gap);
            }
        });
    }

    private static void MarkdownFencesDoNotDependOnLanguage()
    {
        WithOverlay(w =>
        {
            Submit(w, "bloques literales");
            const string plain = "**return 1**\n- No es una lista";
            const string unknown = "# No es un título\n2. **return 2**";
            Complete(w, "``", "`text/", "plain\n" + plain + "\n``", "` \t\r\n# Título posterior\n",
                "```custom/lang extra\n" + unknown + "\n```\n- Lista posterior");
            foreach (string body in new[] { plain, unknown })
            {
                var block = ReplyText(w, body);
                Equal("Consolas", block.FontFamily.Source);
                Equal(true, block.Inlines.OfType<Run>().All(run => run.Foreground == block.Foreground && run.FontWeight == FontWeights.Normal));
            }
            Equal(true, ReplyText(w, "Título posterior").FontSize > 15);
            Equal(true, VisibleText(w, "• Lista posterior"));
        });
    }

    private static void MarkdownBoldKeepsIsolatedAsterisks()
    {
        WithOverlay(w =>
        {
            Submit(w, "negritas");
            Complete(w, "**2 *", " 3 = 6** y **O(n*m)**; ***literal***");
            var block = ReplyText(w, "2 * 3 = 6 y O(n*m); ***literal***");
            var bold = block.Inlines.OfType<Run>().Where(run => run.FontWeight == FontWeights.Bold).Select(run => run.Text);
            Equal("2 * 3 = 6|O(n*m)", string.Join("|", bold));
        });
    }

    private static void MarkdownTableKeepsEscapedPipes()
    {
        WithOverlay(w =>
        {
            Submit(w, "celdas con barras");
            const string missingBoundary = @"| incompleta | final \|";
            Complete(w, "| Izquierda | Derecha |\n| --- | --- |\n| a \\", "| b | termina \\|| \t\n",
                @"| a\\\|b | C:\temp |" + "\n", @"| barra\\| separada |" + "\n", missingBoundary);
            var table = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible && v.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto);
            var cells = Controls(table).OfType<TextBlock>().Select(RenderedText);
            Equal("Izquierda\nDerecha\na | b\ntermina |\na\\|b\nC:\\temp\nbarra\\\nseparada", string.Join("\n", cells));
            Equal(true, VisibleText(w, missingBoundary));
        });
    }

    private const string CopyReplyName = "Copiar respuesta completa";
    private const string CopyCodeName = "Copiar código";
    private const string CopyFailure = "No se pudo copiar. Inténtalo de nuevo.";

    private sealed class FakeClipboard
    {
        internal readonly List<string> Writes = new List<string>();
        internal bool Busy;
        internal int Attempts;

        internal void Write(string text)
        {
            Attempts++;
            if (Busy) throw new COMException("Clipboard busy", unchecked((int)0x800401D0));
            Writes.Add(text);
        }
    }

    private static Button[] CopyButtons(Overlay w, string name)
    {
        return Controls(w).OfType<Button>().Where(b => b.IsVisible && AutomationProperties.GetName(b) == name).ToArray();
    }

    private static void ClickCopy(Button button)
    {
        Equal(true, button.IsEnabled && button.IsTabStop && button.Focusable);
        Equal(true, ToolTipService.GetShowsToolTipOnKeyboardFocus(button));
        Equal(AutomationProperties.GetName(button), button.ToolTip);
        button.BringIntoView();
        Drain();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void ReplyCopyUsesExactText()
    {
        var clipboard = new FakeClipboard();
        const string firstBody = "\r\n\tif (a) **literal**;  \r\n```\n\n";
        string first = "# Título\r\n\r\n````csharp\r\n" + firstBody + "```` \t\r\n";
        const string secondBody = "  dos  \n\t\n";
        string second = "**Otra** \n```custom/lang extra\n" + secondBody + "```\n```\n```\nfin  ";
        WithOverlay(w =>
        {
            Submit(w, "uno");
            int split = first.IndexOf(";  ", StringComparison.Ordinal) + 4; // Split a CRLF across deltas.
            Complete(w, first.Substring(0, split), first.Substring(split));
            Submit(w, "dos");
            Complete(w, second);
            Equal(0, clipboard.Attempts);
            var replies = CopyButtons(w, CopyReplyName);
            var blocks = CopyButtons(w, CopyCodeName);
            Equal(2, replies.Length);
            Equal(3, blocks.Length);
            var speakers = Controls(w).OfType<Button>().Where(b => AutomationProperties.GetName(b) == "Reproducir de nuevo").ToArray();
            for (int i = 0; i < replies.Length; i++) Equal(speakers[i].Parent, replies[i].Parent);
            foreach (var button in replies.Concat(blocks))
            {
                ClickCopy(button);
                var bounds = button.TransformToAncestor(w).TransformBounds(new Rect(button.RenderSize));
                Equal(true, bounds.Left >= 0 && bounds.Right <= w.RenderSize.Width);
            }
            Equal(5, clipboard.Attempts);
            Equal(5, clipboard.Writes.Count);
            var expected = new[] { first, second, firstBody, secondBody, "" };
            for (int i = 0; i < expected.Length; i++) Equal(expected[i], clipboard.Writes[i]);
            Equal(second, SpeechSynthesizer.Spoken);
            History("uno", first);
        }, workAreas: () => new[] { new Rect(0, 0, 290, 550) }, copyText: clipboard.Write);
    }

    private static void ReplyCopyFollowsStreamingAndResume()
    {
        var clipboard = new FakeClipboard();
        var store = new HistoryStore(Path.Combine(scratch, "reply-copy-resume", "history.sqlite3"));
        const string saved = "```sql\r\nSELECT 1\r\n```";
        const string stopped = "```\nprimero\n```\n```python\r\n\n\tparcial  ";
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "guardar");
            Complete(w, saved);
            var id = store.ListThreads().Single().Id;
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            Equal(0, clipboard.Attempts);
            ClickCopy(CopyButtons(w, CopyReplyName).Single());
            ClickCopy(CopyButtons(w, CopyCodeName).Single());
            Equal(saved, clipboard.Writes[0]);
            Equal("SELECT 1\r\n", clipboard.Writes[1]);

            Submit(w, "detener");
            Equal(1, CopyButtons(w, CopyReplyName).Length);
            LocalChat.Delta(stopped);
            Wait(() => VisibleText(w, "```python\r\n\n\tparcial  "));
            Equal(1, CopyButtons(w, CopyReplyName).Length);
            Equal(2, CopyButtons(w, CopyCodeName).Length);
            ClickCopy(CopyButtons(w, CopyCodeName).Last());
            Equal("primero\n", clipboard.Writes[2]);
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LocalChat.Delta(" ignora esto");
            Drain();
            Equal(3, clipboard.Attempts);
            Equal(2, CopyButtons(w, CopyReplyName).Length);
            Equal(3, CopyButtons(w, CopyCodeName).Length);
            ClickCopy(CopyButtons(w, CopyReplyName).Last());
            ClickCopy(CopyButtons(w, CopyCodeName).Last());
            Equal(stopped, clipboard.Writes[3]);
            Equal("\n\tparcial  ", clipboard.Writes[4]);
            Equal(Tuple.Create("guardar", saved), store.ReadThread(id).Turns.Single());
        }, historyStore: store, copyText: clipboard.Write);
    }

    private static void ReplyCopyFeedbackIsLocalAndTemporary()
    {
        var clipboard = new FakeClipboard();
        WithOverlay(w =>
        {
            Submit(w, "copia");
            Complete(w, "```\nuno\n```\n```\ndos\n```");
            Equal(0, clipboard.Attempts);
            var buttons = CopyButtons(w, CopyCodeName);
            Equal(2, buttons.Length);
            var reply = CopyButtons(w, CopyReplyName).Single();
            ClickCopy(buttons[0]);
            Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(ReplyText(w, "Código copiado")));
            Equal(false, VisibleText(w, "Respuesta copiada"));
            clipboard.Busy = true;
            ClickCopy(buttons[1]);
            Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(ReplyText(w, CopyFailure)));
            Equal(true, VisibleText(w, "Código copiado"));
            Equal(2, clipboard.Attempts);
            Equal("uno\n", clipboard.Writes.Single());
            clipboard.Busy = false;
            ClickCopy(buttons[1]);
            Equal(false, VisibleText(w, CopyFailure));
            Equal(2, Controls(w).OfType<TextBlock>().Count(t => t.IsVisible && t.Text == "Código copiado"));
            ClickCopy(reply);
            Equal(true, VisibleText(w, "Respuesta copiada"));
            Wait(() => !VisibleText(w, "Respuesta copiada") && !VisibleText(w, "Código copiado"), 3000);
            clipboard.Busy = true;
            ClickCopy(reply);
            Equal(true, VisibleText(w, CopyFailure));
            Equal(false, VisibleText(w, "Respuesta copiada"));
            Equal(5, clipboard.Attempts);
            Equal(3, clipboard.Writes.Count);
            Wait(() => !VisibleText(w, CopyFailure), 3000);
            ClickCopy(buttons[0]);
            FindButton(w, "Minimizar al orbe").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            OpenPanel(w);
            Equal(false, VisibleText(w, CopyFailure));
            Equal(6, clipboard.Attempts);
        }, copyText: clipboard.Write);
    }

    private static TextBlock ReplyText(Overlay w, string text)
    {
        return Controls(w).OfType<TextBlock>().Single(x => x.IsVisible && RenderedText(x) == text);
    }

    private static void CompleteTail(Overlay w, string tail)
    {
        LocalChat.Delta(tail);
        LocalChat.Completion.SetResult(true);
        Wait(() => VisibleText(w, "Reproduciendo respuesta"));
        SpeechSynthesizer.Last.Complete();
        Wait(() => VisibleText(w, "Respuesta disponible"));
    }

    private static void MarkdownKeepsRawAndPrivate()
    {
        const string question = "**Pregunta literal**";
        const string raw = "# Guardado\r\n\r\n**exacto**  \r\n```sql\nselect 1\n```\n";
        const string quote = "**texto de pantalla**";
        const string screenReply = "## Solo visible\nCita: " + quote;
        var store = new HistoryStore(Path.Combine(scratch, "markdown-raw", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            SetSuggestions(w, true);
            Submit(w, question);
            Equal(question, LocalChat.Question);
            Complete(w, raw.Substring(0, 11), raw.Substring(11));
            Equal(true, VisibleText(w, "Guardado"));
            var id = store.ListThreads().Single().Id;
            Equal(Tuple.Create(question, raw), store.ReadThread(id).Turns.Single());
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            Equal(true, VisibleText(w, "Guardado"));
            Equal(true, VisibleText(w, question));
            LastReadButton(w).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(raw, SpeechSynthesizer.Spoken);
            SpeechSynthesizer.Last.Complete();
            Wait(() => VisibleText(w, "Respuesta disponible"));
            FindButton(w, "Seleccionar texto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => VisibleText(w, quote));
            Submit(w, "Prefiero respuestas breves");
            Equal(quote, LocalChat.ScreenText);
            History(question, raw);
            Complete(w, screenReply);
            Equal(true, VisibleText(w, "Solo visible"));
            Equal(false, HasMemoryConfirmation(w));
            Equal(1, store.ListThreads().Length);
            Equal(Tuple.Create(question, raw), store.ReadThread(id).Turns.Single());
            Submit(w, "después");
            History(question, raw);
            Equal(null, LocalChat.ScreenText);
            Equal(false, VisibleText(w, "Solo visible"));
        }, store, pickScreen: (window, mode) => Task.FromResult(quote));
    }

    private static void KeepsOnlySuccessfulTurns()
    {
        WithOverlay(w =>
        {
            Submit(w, "inicio");
            Complete(w, "respuesta ", "completa\n");
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "fallida");
            History("inicio", "respuesta completa\n");
            LocalChat.Delta("error parcial");
            LocalChat.Completion.SetException(new InvalidOperationException("Error esperado"));
            Wait(() => VisibleText(w, "Error esperado"));

            Submit(w, "reemplazada");
            var staleDelta = LocalChat.Delta;
            var staleCompletion = LocalChat.Completion;
            var staleToken = LocalChat.Token;
            LocalChat.Delta("parte cancelada");
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Submit(w, "siguiente");
            Equal(true, staleToken.IsCancellationRequested);
            staleDelta("parte atrasada");
            staleCompletion.SetResult(true);
            Complete(w, "respuesta nueva");
            Submit(w, "final");
            History("inicio", "respuesta completa\n", "siguiente", "respuesta nueva");
        });
    }

    private static void BoundsHistory()
    {
        WithOverlay(w =>
        {
            for (int i = 0; i < 9; i++)
            {
                Submit(w, "P" + i);
                Complete(w, "R" + i);
            }
            Submit(w, "b");
            History(Enumerable.Range(1, 8).SelectMany(i => new[] { "P" + i, "R" + i }).ToArray());

            string firstHalf = new string('x', 7999);
            string secondHalf = string.Concat(Enumerable.Repeat("😀", 3999)) + ".";
            Complete(w, firstHalf);
            Submit(w, "c");
            Complete(w, secondHalf);
            Submit(w, "d");
            History("b", firstHalf, "c", secondHalf);
            Complete(w, firstHalf + secondHalf + "!!");
            Submit(w, "e");
            History();
            Complete(w, "nuevo tramo");
            Submit(w, "sigue");
            History("e", "nuevo tramo");
        });
    }

    private static void NewConversationClears()
    {
        WithOverlay(w =>
        {
            Submit(w, "inicio");
            Complete(w, "respuesta anterior");
            Submit(w, "pendiente");
            var staleDelta = LocalChat.Delta;
            var staleCompletion = LocalChat.Completion;
            var staleToken = LocalChat.Token;
            var input = Controls(w).OfType<TextBox>().Single();
            input.Text = "borrador";
            w.NewConversation();
            Equal(false, w.IsVisible);
            Equal(true, staleToken.IsCancellationRequested);
            w.InvokeFrom(new Point(0, 0));
            OpenPanel(w);
            staleDelta("texto atrasado");
            staleCompletion.SetResult(true);
            Drain();
            Equal("", input.Text);
            Equal(false, input.CanUndo);
            Equal(false, VisibleText(w, "texto atrasado"));
            Equal(false, VisibleText(w, "respuesta anterior"));
            Equal(true, VisibleText(w, "Lista para responder"));
            Submit(w, "consulta nueva");
            History();
        });
    }

    private static void SavedEngineChangeClears()
    {
        WithOverlay(w =>
        {
            Submit(w, "inicio");
            Complete(w, "respuesta anterior");
            SaveSettings(w, ChatProvider.Ollama, "otro-inactivo");
            Submit(w, "consulta con contexto");
            History("inicio", "respuesta anterior");
            var staleToken = LocalChat.Token;
            var staleCompletion = LocalChat.Completion;
            SaveSettings(w, ChatProvider.Magnitude, "otro-inactivo");
            Equal(true, staleToken.IsCancellationRequested);
            SaveSettings(w, ChatProvider.Ollama, "otro-inactivo");
            staleCompletion.SetResult(true);
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "consulta nueva");
            History();
            Complete(w, "otra respuesta");
            SaveSettings(w, ChatProvider.Ollama, "otro-inactivo", "otro-activo");
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "modelo nuevo");
            Equal("otro-activo", LocalChat.Model);
            History();
        });
    }

    private static void SaveSettings(Overlay w, ChatProvider provider, string magnitudeModel, string ollamaModel = null)
    {
        var window = SettingsWindow.CreateForCurrentUser();
        window.Saved += w.SettingsSaved;
        Controls(window).OfType<ComboBox>().Single().SelectedItem = provider;
        Controls(window).OfType<TextBox>().Single(t => t.Text == SettingsStore.Current.MagnitudeModelId).Text = magnitudeModel;
        if (ollamaModel != null)
            Controls(window).OfType<TextBox>().Single(t => t.Text == SettingsStore.Current.OllamaModelId).Text = ollamaModel;
        Controls(window).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Equal(provider, SettingsStore.Current.Provider);
        Equal(magnitudeModel, SettingsStore.Current.MagnitudeModelId);
    }

    private static void ExternalEngineChangeClears()
    {
        WithOverlay(w =>
        {
            Submit(w, "inicio");
            Complete(w, "respuesta anterior");
            SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Ollama, "magnitude:small", "ollama:nuevo");
            Submit(w, "consulta nueva");
            Equal("ollama:nuevo", LocalChat.Model);
            History();
            Complete(w, "respuesta con nuevo modelo");
            SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Magnitude, "ollama:nuevo", "ollama:nuevo");
            Submit(w, "otro proveedor mismo ID");
            Equal("Magnitude", LocalChat.Provider);
            History();
        });
    }

    private static void SavesOnlyOptedInCompletions()
    {
        string path = Path.Combine(scratch, "opt-in", "history.sqlite3");
        var store = new HistoryStore(path);
        WithOverlay(w =>
        {
            Submit(w, "solo memoria");
            Complete(w, "respuesta privada");
            Equal(false, Directory.Exists(Path.GetDirectoryName(path)));
            Submit(w, "iniciada sin permiso");
            SetHistory(w, true);
            Complete(w, "tampoco guardar");
            Equal(false, Directory.Exists(Path.GetDirectoryName(path)));
            Submit(w, "fallida");
            LocalChat.Delta("parte no guardada");
            LocalChat.Completion.SetException(new InvalidOperationException("Error esperado"));
            Wait(() => VisibleText(w, "Error esperado"));
            Equal(false, Directory.Exists(Path.GetDirectoryName(path)));
            Submit(w, "primera guardada");
            History("solo memoria", "respuesta privada", "iniciada sin permiso", "tampoco guardar");
            Complete(w, "respuesta completa");
            var id = store.ListThreads().Single().Id;
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "segunda guardada");
            Complete(w, "sigue");
            var row = store.ListThreads().Single();
            Equal(id, row.Id);
            Equal("primera guardada", row.FirstQuestion);
            var thread = store.ReadThread(id);
            Equal(ChatProvider.Ollama, thread.Provider);
            Equal("local:small", thread.ModelId);
            Equal("primera guardada=respuesta completa|segunda guardada=sigue", SavedTurns(thread));
        }, store);
    }

    private static void OptOutInvalidatesPendingSave()
    {
        var store = new HistoryStore(Path.Combine(scratch, "opt-out", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "guardada");
            Complete(w, "una");
            var id = store.ListThreads().Single().Id;
            Submit(w, "pendiente");
            SetHistory(w, false);
            SetHistory(w, true);
            Complete(w, "solo memoria");
            Equal(id, store.ListThreads().Single().Id);
            Equal("guardada=una", SavedTurns(store.ReadThread(id)));
            Submit(w, "nueva al volver a activar");
            History("guardada", "una", "pendiente", "solo memoria");
            Complete(w, "dos");
            Equal(2, store.ListThreads().Length);
            Equal("nueva al volver a activar=dos", SavedTurns(store.ReadThread(store.ListThreads()[0].Id)));
            Equal("guardada=una", SavedTurns(store.ReadThread(id)));
        }, store);
    }

    private static void NewConversationDetachesSavedThread()
    {
        var store = new HistoryStore(Path.Combine(scratch, "detach", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "anterior");
            Complete(w, "una");
            var id = store.ListThreads().Single().Id;
            Submit(w, "pendiente");
            var previous = LocalChat.Completion;
            var token = LocalChat.Token;
            w.NewConversation();
            Equal(true, token.IsCancellationRequested);
            w.InvokeFrom(new Point(0, 0));
            previous.SetResult(true);
            Submit(w, "separada");
            History();
            Complete(w, "dos");
            Equal(2, store.ListThreads().Length);
            Equal("anterior=una", SavedTurns(store.ReadThread(id)));
            Equal("separada=dos", SavedTurns(store.ReadThread(store.ListThreads()[0].Id)));
        }, store);
    }

    private static void BrowseAndResumeExplicitly()
    {
        var store = new HistoryStore(Path.Combine(scratch, "resume", "history.sqlite3"));
        var id = store.CreateThread(ChatProvider.Ollama, "local:small", "Primera pregunta", new string('x', 15980));
        for (int i = 1; i < 10; i++) store.AppendTurn(id, "P" + i, "R" + i);
        var otherEngine = store.CreateThread(ChatProvider.Magnitude, "local:small", "otro motor", "no usar");
        var otherModel = store.CreateThread(ChatProvider.Ollama, "LOCAL:small", "otro modelo", "no usar");
        WithOverlay(w =>
        {
            Equal(null, LocalChat.Question);
            Submit(w, "sin restauración automática");
            History();
            var pending = LocalChat.Token;
            var completion = LocalChat.Completion;
            Equal("Para retomar este hilo, selecciona Ollama y el modelo «LOCAL:small» en «Configuración…», guarda los cambios y vuelve a intentarlo.",
                w.ResumeThread(otherModel));
            Equal(false, pending.IsCancellationRequested);
            Equal(true, w.IsVisible);
            Equal(3, store.ListThreads().Length);

            var window = new HistoryWindow(w);
            try
            {
                window.Show();
                var list = Controls(window).OfType<ListBox>().Single();
                var resume = Controls(window).OfType<Button>().Single(b => (string)b.Content == "_Retomar");
                list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(item => (Guid)item.Tag == otherEngine);
                resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, VisibleText(window, "Para retomar este hilo, selecciona Magnitude y el modelo «local:small» en «Configuración…», guarda los cambios y vuelve a intentarlo."));
                var row = store.ListThreads().Single(t => t.Id == id);
                list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(item => (Guid)item.Tag == id);
                Equal(row.UpdatedUtc.ToLocalTime().ToString("g") + " · Primera pregunta",
                    AutomationProperties.GetName((ListBoxItem)list.SelectedItem));
                var detail = Controls(window).OfType<TextBox>().Single();
                Equal(true, detail.IsReadOnly);
                Equal(true, detail.Text.Contains("Primera pregunta" + Environment.NewLine + "Respuesta" + Environment.NewLine + new string('x', 15980)));
                Equal(true, detail.Text.Contains("P9" + Environment.NewLine + "Respuesta" + Environment.NewLine + "R9"));
                Equal(false, pending.IsCancellationRequested);
                resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, VisibleText(window, "Hilo retomado. La próxima pregunta a Vega usará su contexto reciente."));
                Equal(true, pending.IsCancellationRequested);
                Equal("sin restauración automática", LocalChat.Question);
                Equal(10, store.ReadThread(id).Turns.Length);
            }
            finally { window.Close(); }
            completion.SetResult(true);
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "consulta explícita");
            History(Enumerable.Range(2, 8).SelectMany(i => new[] { "P" + i, "R" + i }).ToArray());
            Complete(w, "solo memoria");
            Equal(10, store.ReadThread(id).Turns.Length);
            SetHistory(w, true);
            Submit(w, "continúa el hilo");
            Complete(w, "ahora guardada");
            Equal(3, store.ListThreads().Length);
            Equal(11, store.ReadThread(id).Turns.Length);
            Equal("continúa el hilo", store.ReadThread(id).Turns.Last().Item1);
        }, store);
    }

    private static void BrowseUnreadablePreview()
    {
        string path = Path.Combine(scratch, "unreadable-preview", "history.sqlite3");
        var store = new HistoryStore(path);
        var kept = store.CreateThread(ChatProvider.Ollama, "local:small", "activa", "una");
        var unreadable = store.CreateThread(ChatProvider.Ollama, "local:small", "no mostrar", "tampoco mostrar");
        string label = store.ListThreads()[0].UpdatedUtc.ToLocalTime().ToString("g") + " · Vista previa no disponible";
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        using (var update = db.Prepare("UPDATE turns SET question = X'00' WHERE thread_id = ?1"))
        {
            update.Bind(1, unreadable.ToByteArray());
            update.Execute();
        }

        WithOverlay(w =>
        {
            Equal(null, w.ResumeThread(kept));
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "pendiente");
            var pending = LocalChat.Token;
            var window = new HistoryWindow(w);
            try
            {
                window.Show();
                var list = Controls(window).OfType<ListBox>().Single();
                var detail = Controls(window).OfType<TextBox>().Single();
                var resume = Controls(window).OfType<Button>().Single(b => (string)b.Content == "_Retomar");
                var delete = Controls(window).OfType<Button>().Single(b => (string)b.Content == "_Eliminar…");
                Equal(2, list.Items.Count);
                list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(item => (Guid)item.Tag == kept);
                Equal(true, detail.Text.Contains("activa"));
                Equal(true, resume.IsEnabled);

                list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(item => (Guid)item.Tag == unreadable);
                var selected = (ListBoxItem)list.SelectedItem;
                Equal(label, ((TextBlock)selected.Content).Text);
                Equal(label, AutomationProperties.GetName(selected));
                Equal("", detail.Text);
                Equal(true, VisibleText(window, "No se pudo leer este hilo. Revisa el historial y vuelve a intentarlo."));
                Equal(false, resume.IsEnabled);
                Equal(true, delete.IsEnabled);
                resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, VisibleText(window, "No se pudo retomar este hilo. La conversación activa no cambió."));
                Equal(false, pending.IsCancellationRequested);
                Equal("pendiente", LocalChat.Question);
                History("activa", "una");
                Equal(2, store.ListThreads().Length);
            }
            finally { window.Close(); }
        }, store);
    }

    private static void DeleteClearsOnlyActiveThread()
    {
        var store = new HistoryStore(Path.Combine(scratch, "delete", "history.sqlite3"));
        var active = store.CreateThread(ChatProvider.Ollama, "local:small", "activa", "una");
        var other = store.CreateThread(ChatProvider.Ollama, "local:small", "otra", "dos");
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Equal(null, w.ResumeThread(active));
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "pendiente");
            History("activa", "una");
            var token = LocalChat.Token;
            var delta = LocalChat.Delta;
            var completion = LocalChat.Completion;
            Equal(true, w.DeleteThread(other));
            Equal(false, token.IsCancellationRequested);
            Equal(null, store.ReadThread(other));
            Equal(true, w.DeleteThread(active));
            Equal(true, token.IsCancellationRequested);
            Equal(false, w.IsVisible);
            w.InvokeFrom(new Point(0, 0));
            delta("atrasada");
            completion.SetResult(true);
            Drain();
            Equal(false, VisibleText(w, "atrasada"));
            Equal(0, store.ListThreads().Length);
            Submit(w, "nueva");
            History();
            Complete(w, "separada");
            Equal(null, store.ReadThread(active));
            Equal("nueva=separada", SavedTurns(store.ReadThread(store.ListThreads().Single().Id)));
        }, store);
    }

    private static void DeleteAfterOptOutClearsContext() { AssertDeletingDetachedThreadClearsContext(false); }

    private static void DeleteAfterReenableClearsContext() { AssertDeletingDetachedThreadClearsContext(true); }

    private static void AssertDeletingDetachedThreadClearsContext(bool reenable)
    {
        var store = new HistoryStore(Path.Combine(scratch, "delete-detached-" + reenable, "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "delete-this-private-question");
            Complete(w, "delete-this-private-answer");
            var id = store.ListThreads().Single().Id;
            SetHistory(w, false);
            if (reenable)
            {
                SetHistory(w, true);
                Submit(w, "hilo nuevo");
                History("delete-this-private-question", "delete-this-private-answer");
                Complete(w, "otra respuesta");
                Equal("delete-this-private-question=delete-this-private-answer", SavedTurns(store.ReadThread(id)));
                Equal("hilo nuevo=otra respuesta", SavedTurns(store.ReadThread(store.ListThreads().First().Id)));
                Equal(2, store.ListThreads().Length);
            }
            Submit(w, "pendiente");
            if (reenable) History("delete-this-private-question", "delete-this-private-answer", "hilo nuevo", "otra respuesta");
            else History("delete-this-private-question", "delete-this-private-answer");
            var token = LocalChat.Token;
            var staleDelta = LocalChat.Delta;
            var staleCompletion = LocalChat.Completion;
            Equal(true, w.DeleteThread(id));
            Equal(null, store.ReadThread(id));
            bool canceled = token.IsCancellationRequested;
            staleDelta("respuesta atrasada");
            staleCompletion.SetResult(true);
            Drain();
            w.Dismiss();
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "después de eliminar");
            Equal("canceled=True; outbound=", "canceled=" + canceled + "; outbound=" +
                string.Join("|", LocalChat.History.Select(turn => turn.Item1 + "=" + turn.Item2)));
            Equal(reenable ? 1 : 0, store.ListThreads().Length);
            if (reenable) Equal("hilo nuevo=otra respuesta", SavedTurns(store.ReadThread(store.ListThreads().Single().Id)));
        }, store);
    }

    private static void MissingThreadIsNotRecreated()
    {
        var store = new HistoryStore(Path.Combine(scratch, "missing", "history.sqlite3"));
        var id = store.CreateThread(ChatProvider.Ollama, "local:small", "activa", "una");
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Equal(null, w.ResumeThread(id));
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "pendiente");
            store.DeleteThread(id);
            Complete(w, "no recrear");
            Equal(true, VisibleText(w, "No se guardó este intercambio: el hilo ya no está en el historial."));
            Equal(0, store.ListThreads().Length);
        }, store);
    }

    private static void SaveFailureKeepsChatUsable()
    {
        string path = Path.Combine(scratch, "blocked.sqlite3");
        File.WriteAllText(path, "No es SQLite");
        WithOverlay(w =>
        {
            SetHistory(w, true);
            Submit(w, "pregunta");
            Complete(w, "respuesta válida");
            Equal(true, VisibleText(w, "No se pudo guardar este intercambio. La respuesta sigue disponible aquí. Revisa el acceso a la carpeta de Vega."));
            Equal(true, VisibleText(w, "respuesta válida"));
            Equal("No es SQLite", File.ReadAllText(path));
            Submit(w, "sigue en memoria");
            History("pregunta", "respuesta válida");
        }, new HistoryStore(path));
    }

    private static void MemoryRequiresExplicitConfirmation()
    {
        string path = Path.Combine(scratch, "command", "memories.sqlite3");
        var store = new MemoryStore(path);
        int accesses = 0;
        WithOverlay(w =>
        {
            SettingsStore.Current.ModelId = "";
            string exact = new string('x', 493) + "  «sí» ";
            Submit(w, "  vEgA ,  RECUERDA  QUE:  " + exact);
            Equal(true, VisibleText(w, exact));
            Equal(false, FindButton(w, "Guardar recuerdo").IsDefault);
            AssertControlsFit(w, "Guardar recuerdo", "No guardar");
            Equal(0, accesses);
            Equal(false, File.Exists(path));
            AssertCommandPrivate(w, null);
            PressEnter(w, "");
            Equal(false, File.Exists(path));
            FindButton(w, "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "No se guardó ningún recuerdo."));
            Equal(false, VisibleText(w, exact));
            Equal(0, store.List().Length);

            SettingsStore.Error = new System.Xml.XmlException();
            Submit(w, "Vega, recuerda que " + exact);
            Equal(true, VisibleText(w, exact));
            AssertCommandPrivate(w, null);
            FindButton(w, "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(0, accesses);
            Submit(w, "recuerda que " + exact);
            Equal(true, VisibleText(w, exact));
            FindButton(w, "Guardar recuerdo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "Recuerdo guardado en este equipo."));
            Equal(false, VisibleText(w, exact));
            Equal(exact, store.List().Single().Text);
            AssertCommandPrivate(w, null);

            SettingsStore.Error = null;
            foreach (var invalid in new[] { "recuerda que:  ", "Vega recuerda que " + exact + "x" })
            {
                Submit(w, invalid);
                Equal(true, VisibleText(w, invalid.Length > 500 ?
                    "El recuerdo no puede superar 500 unidades UTF-16." : "El recuerdo no puede estar vacío."));
                AssertCommandPrivate(w, null);
                Equal(exact, store.List().Single().Text);
            }
            Submit(w, "Vega: recuerda que no guardar al cerrar");
            var abandoned = FindButton(w, "Guardar recuerdo");
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            abandoned.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.InvokeFrom(new Point(0, 0));
            Equal(false, VisibleText(w, "no guardar al cerrar"));
            Equal(1, accesses);
            Equal(exact, store.List().Single().Text);
            AssertCommandPrivate(w, null);
        }, memoryStore: () => { accesses++; return store; });
    }

    private static void MemoryResolvesCommandAndSuggestion()
    {
        var store = new MemoryStore(Path.Combine(scratch, "review-overlay", "memories.sqlite3"));
        Guid id = store.Add("No prefiero el café");
        WithOverlay(w =>
        {
            long revision = MemoryStore.Revision;
            foreach (bool cancel in new[] { true, false })
            {
                Submit(w, "Vega recuerda que No prefiero el café.");
                ResolutionTest.During(() => FindButton(w, "Guardar recuerdo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), dialog =>
                {
                    ResolutionTest.Click(dialog, "_Mantener ambos");
                    ResolutionTest.HasText(dialog, "Se añadirá:\nNo prefiero el café.");
                    Equal(1, store.List().Length);
                    Equal(revision, MemoryStore.Revision);
                    ResolutionTest.Click(dialog, cancel ? "_Cancelar" : "_Confirmar");
                });
                Equal(true, VisibleText(w, cancel ? "No se guardó ningún recuerdo." : "Recuerdo guardado en este equipo."));
                Equal(cancel ? 1 : 2, store.List().Length);
                Equal(cancel ? revision : revision + 1, MemoryStore.Revision);
                Equal(id, store.List()[0].Id);
                AssertCommandPrivate(w, null);
            }

            SetSuggestions(w, true);
            Submit(w, "Prefiero el café");
            Complete(w, "Respuesta original");
            ResolutionTest.During(() => FindButton(w, "Guardar recuerdo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), dialog =>
            {
                var matches = Controls(dialog).OfType<CheckBox>().ToArray();
                Equal(2, matches.Length);
                matches[0].IsChecked = true;
                ResolutionTest.Click(dialog, "_Ver resultado");
                ResolutionTest.HasText(dialog, "Resultado:\nPrefiero el café");
                Equal("No prefiero el café", store.List()[0].Text);
                Equal(revision + 1, MemoryStore.Revision);
                ResolutionTest.Click(dialog, "_Confirmar");
            });
            Equal(true, VisibleText(w, "Respuesta original"));
            Equal(true, VisibleText(w, "Recuerdo guardado en este equipo."));
            var saved = store.List();
            Equal(2, saved.Length);
            Equal(id, saved[0].Id);
            Equal("Prefiero el café", saved[0].Text);
            Equal("No prefiero el café.", saved[1].Text);
            Equal(revision + 2, MemoryStore.Revision);
        }, memoryStore: () => store);
    }

    private static void MemoryAcceptsOpeningPunctuationAfterAddress()
    {
        var history = new HistoryStore(Path.Combine(scratch, "command-punctuation", "history.sqlite3"));
        WithOverlay(w =>
        {
            SettingsStore.Current.SaveHistory = true;
            const string text = "mi cita médica es el jueves!";
            Submit(w, "Vega, ¡recuerda que " + text);
            Equal(true, VisibleText(w, text));
            AssertCommandPrivate(w, null);
            FindButton(w, "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "No se guardó ningún recuerdo."));
            Equal(0, history.ListThreads().Length);
        }, history);
    }

    private static void MemoryUsesLastReadIdentityWithoutChat()
    {
        var history = new HistoryStore(Path.Combine(scratch, "command-identity", "history.sqlite3"));
        WithOverlay(w =>
        {
            SettingsStore.Current.SaveHistory = true;
            const string text = "prefiero ejemplos";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Submit(w, "Nova, recuerda que " + text);
                Equal(true, VisibleText(w, text));
                AssertCommandPrivate(w, null);
                FindButton(w, "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, VisibleText(w, "No se guardó ningún recuerdo."));
                Equal(0, history.ListThreads().Length);
                SettingsStore.Error = new System.Xml.XmlException();
            }
        }, history);
    }

    private static void MemoryCommandStopsWithoutChangingHistory()
    {
        var history = new HistoryStore(Path.Combine(scratch, "command-history", "history.sqlite3"));
        WithOverlay(w =>
        {
            SettingsStore.Current.AssistantName = "Nova Azul";
            SetHistory(w, true);
            Submit(w, "antes");
            Complete(w, "respuesta");
            Submit(w, "en curso");
            var token = LocalChat.Token;
            var staleDelta = LocalChat.Delta;
            var staleCompletion = LocalChat.Completion;
            PressEnter(w, "nOvA   aZuL: recuerda que texto privado");
            Equal(true, token.IsCancellationRequested);
            Equal(true, VisibleText(w, "texto privado"));
            staleDelta("respuesta atrasada");
            staleCompletion.SetResult(true);
            Drain();
            Equal(false, VisibleText(w, "respuesta atrasada"));
            FindButton(w, "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertCommandPrivate(w, "en curso", "respuesta", previousReplies: 1);
            Equal(false, VisibleText(w, "texto privado"));
            Equal(true, VisibleText(w, "respuesta"));
            Equal("antes=respuesta", SavedTurns(history.ReadThread(history.ListThreads().Single().Id)));
            Submit(w, "después");
            Equal("Eres Nova Azul.\nEstilo de respuesta: Breve", LocalChat.System);
            History("antes", "respuesta");
            Complete(w, "continúa");
            Equal("antes=respuesta|después=continúa", SavedTurns(history.ReadThread(history.ListThreads().Single().Id)));
        }, history);
    }

    private static void UsesFreshOptedInMemories()
    {
        var path = Path.Combine(scratch, "fresh", "memories.sqlite3");
        var store = new MemoryStore(path);
        var id = store.Add("primero");
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            db.Execute("INSERT INTO memories(id, text) VALUES (randomblob(16), X'00')");
        int accesses = 0;
        WithOverlay(w =>
        {
            Submit(w, "recuerda quehaceres");
            Equal("recuerda quehaceres", LocalChat.Question);
            Equal(null, LocalChat.PersonalMemories);
            Equal(0, accesses);
            Complete(w, "respuesta");
            SettingsStore.Current.UseMemories = true;
            Submit(w, "con recuerdos");
            Equal("primero", LocalChat.PersonalMemories.Single());
            Equal(true, VisibleText(w, "No se pudieron leer algunos recuerdos personales. Esos recuerdos no se enviaron."));
            History("recuerda quehaceres", "respuesta");
            Complete(w, "respuesta contextual");
            store.Edit(id, "actualizado");
            w.NewConversation();
            w.InvokeFrom(new Point(0, 0));
            Submit(w, "nuevo hilo");
            Equal("actualizado", LocalChat.PersonalMemories.Single());
            History();
            Complete(w, "respuesta nueva");
            SettingsStore.Current.UseMemories = false;
            Submit(w, "sin recuerdos");
            Equal(null, LocalChat.PersonalMemories);
            Equal(2, accesses);
        }, memoryStore: () => { accesses++; return store; });
    }

    private static void MemoryFailuresAreVisible()
    {
        string path = Path.Combine(scratch, "broken-memories.sqlite3");
        File.WriteAllText(path, "No es SQLite");
        WithOverlay(w =>
        {
            Submit(w, "Vega recuerda que no se debe filtrar");
            FindButton(w, "Guardar recuerdo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, VisibleText(w, "No se pudo guardar el recuerdo. Revisa el acceso o el espacio para recuerdos."));
            Equal(false, VisibleText(w, "no se debe filtrar"));
            AssertCommandPrivate(w, null);
            SettingsStore.Current.UseMemories = true;
            Submit(w, "consulta");
            Equal(true, VisibleText(w, "No se pudieron leer los recuerdos personales. Revisa el acceso o desactiva «Usar recuerdos»."));
            Equal(null, LocalChat.Question);
            Equal("No es SQLite", File.ReadAllText(path));
            SettingsStore.Current.UseMemories = false;
            Submit(w, "consulta sin recuerdos");
            Equal("consulta sin recuerdos", LocalChat.Question);
            Equal(null, LocalChat.PersonalMemories);
        }, memoryStore: () => new MemoryStore(path));
    }

    private static void SuggestsOnlyAfterReplyAndWaitsForConsent()
    {
        var path = Path.Combine(scratch, "suggestions", "memories.sqlite3");
        var store = new MemoryStore(path);
        int accesses = 0;
        WithOverlay(w =>
        {
            const string preference = "Prefiero respuestas breves";
            Submit(w, preference);
            Complete(w, "Entendido");
            Equal(false, HasMemoryConfirmation(w));
            SetSuggestions(w, true);
            Equal(false, SettingsStore.Current.SaveHistory);
            Equal(false, SettingsStore.Current.UseMemories);
            Equal(false, HasMemoryConfirmation(w));

            string[] facts = { preference, "Trabajo como desarrollador de software.", "Mi perro se llama Max" };
            for (int i = 0; i < facts.Length; i++)
            {
                Submit(w, facts[i]);
                Equal(facts[i], LocalChat.Question);
                Equal(null, LocalChat.PersonalMemories);
                Equal(false, HasMemoryConfirmation(w));
                if (i == 0)
                {
                    History(preference, "Entendido");
                    FindButton(w, "Orbe de Vega").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Equal(false, Controls(w).OfType<TextBox>().Single().IsVisible);
                }
                var request = LocalChat.Completion;
                Complete(w, "Respuesta original");
                Equal(request, LocalChat.Completion);
                Equal(true, VisibleText(w, "Respuesta original"));
                Equal(true, VisibleText(w, "¿Guardar este recuerdo?"));
                // The first suggestion repeats a question already visible in the conversation.
                Equal(i == 0 ? 3 : 2, Controls(w).OfType<TextBlock>().Count(t => t.IsVisible && t.Text == facts[i]));
                Equal(false, FindButton(w, "Guardar recuerdo").IsDefault);
                AssertControlsFit(w, "Guardar recuerdo", "No guardar", "Reproducir de nuevo");
                Equal(0, accesses);
                Equal(false, File.Exists(path));
                var read = LastReadButton(w);
                read.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal("Respuesta original", SpeechSynthesizer.Spoken);
                FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, HasMemoryConfirmation(w));
                read.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                FindButton(w, i == 2 ? "Guardar recuerdo" : "No guardar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(true, VisibleText(w, i == 2 ? "Recuerdo guardado en este equipo." : "No se guardó ningún recuerdo."));
                Equal(false, HasMemoryConfirmation(w));
                Equal(true, VisibleText(w, "Respuesta original"));
                Equal("Respuesta original", SpeechSynthesizer.Spoken);
                SpeechSynthesizer.Last.Complete();
                Wait(() => VisibleText(w, "Respuesta disponible"));
            }
            Equal(1, accesses);
            Equal(facts[2], store.List().Single().Text);
            Submit(w, "otra pregunta");
            History(preference, "Entendido", facts[0], "Respuesta original",
                facts[1], "Respuesta original", facts[2], "Respuesta original");
        }, memoryStore: () => { accesses++; return store; });
    }

    private static void SkipsIndirectAndUnsuccessfulTurns()
    {
        WithOverlay(w =>
        {
            SetSuggestions(w, true);
            foreach (var text in new[] { "¿Prefiero respuestas breves?", "«Prefiero respuestas breves»",
                "Creo que prefiero respuestas breves", "No prefiero respuestas breves", "Si trabajo como docente",
                "Prefiero que me respondas brevemente", "Prefiero respuestas breves. Mi perro se llama Max",
                "Trabajo como docente y mi perro se llama Max", "Prefiero respuestas breves\nMi perro se llama Max",
                "Prefiero " + new string('a', 492), "Prefiero" })
            {
                Submit(w, text);
                Equal(text, LocalChat.Question);
                Complete(w, "Prefiero respuestas breves");
                Equal(false, HasMemoryConfirmation(w));
            }

            const string fact = "Mi perro se llama Max";
            Submit(w, fact);
            LocalChat.Delta("Respuesta parcial");
            LocalChat.Completion.SetException(new InvalidOperationException("Error local"));
            Wait(() => VisibleText(w, "Error local"));
            Equal(false, HasMemoryConfirmation(w));

            Submit(w, fact);
            var canceled = LocalChat.Completion;
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, LocalChat.Token.IsCancellationRequested);
            canceled.SetResult(true);
            Drain();
            Equal(false, HasMemoryConfirmation(w));
        });
    }

    private static void DiscardsStaleSuggestions()
    {
        var history = new HistoryStore(Path.Combine(scratch, "suggestions-history", "history.sqlite3"));
        const string fact = "Mi perro se llama Max";
        var thread = history.CreateThread(ChatProvider.Ollama, "local:small", fact, "Respuesta anterior");
        WithOverlay(w =>
        {
            Submit(w, fact);
            SetSuggestions(w, true);
            Complete(w, "Activado a mitad de turno");
            Equal(false, HasMemoryConfirmation(w));

            Submit(w, fact);
            SetSuggestions(w, false);
            SetSuggestions(w, true);
            Complete(w, "Desactivado a mitad de turno");
            Equal(false, HasMemoryConfirmation(w));

            Action<Action> stale = invalidate =>
            {
                PressEnter(w, fact);
                Complete(w, "Respuesta válida");
                var accept = FindButton(w, "Guardar recuerdo");
                invalidate();
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                w.InvokeFrom(new Point(0, 0));
                Equal(false, HasMemoryConfirmation(w));
            };
            stale(() => SetSuggestions(w, false));
            Equal(true, VisibleText(w, "Respuesta válida"));
            SetSuggestions(w, true);
            stale(() => PressEnter(w, "Siguiente pregunta"));
            stale(() => w.Dismiss());
            stale(() => w.NewConversation());
            stale(() => Equal(null, w.ResumeThread(thread)));
            Submit(w, "Pregunta del hilo retomado");
            History(fact, "Respuesta anterior");
            Complete(w, "Respuesta nueva");
            Equal(false, HasMemoryConfirmation(w));

            Submit(w, fact);
            Complete(w, "Configuración posteriormente ilegible");
            SettingsStore.Error = new System.Xml.XmlException();
            FindButton(w, "Guardar recuerdo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, HasMemoryConfirmation(w));
            Equal(true, VisibleText(w, "Configuración posteriormente ilegible"));
        }, history);
    }

    private static void SemanticSearchSettingsRoundTrip()
    {
        SettingsStore.Error = null;
        SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Magnitude, "magnitude:small", "local:small");
        const string model = "nomic-embed-text:latest";
        for (int step = 0; step < 4; step++)
        {
            var window = SettingsWindow.CreateForCurrentUser();
            try
            {
                var label = Controls(window).OfType<Label>().SingleOrDefault(l => (string)l.Content == "Modelo de _embeddings en Ollama");
                if (label == null) throw new Exception("Falta el campo del modelo de embeddings");
                var input = (TextBox)label.Target;
                Equal(label, AutomationProperties.GetLabeledBy(input));
                var option = Controls(window).OfType<CheckBox>().Single(c =>
                    AutomationProperties.GetName(c) == "Activar búsqueda automática");
                var local = Controls(window).OfType<CheckBox>().Single(c =>
                    AutomationProperties.GetName(c) == "Usar EmbeddingGemma local (CPU)");
                Equal(true, input.IsTabStop && local.IsTabStop && option.IsTabStop);
                Equal("Al guardar, Vega indexará tus recuerdos e historial en segundo plano con la CPU, incluso sin búsqueda automática. "
                    + "El índice cifrado se conserva al desactivar esta opción. Requiere instalar EmbeddingGemma; no usa Ollama.", AutomationProperties.GetHelpText(local));
                Equal("Si no eliges EmbeddingGemma, la búsqueda usa Ollama local, incluso si chateas con Magnitude. "
                    + "Indica un modelo de embeddings ya instalado; Vega no lo descarga automáticamente.", AutomationProperties.GetHelpText(input));
                Equal("Desactivada por defecto. Al activarla, autorizas procesar recuerdos e historial guardados aunque «Guardar historial» "
                    + "y «Usar recuerdos» estén desactivados. En lugar de todos los recuerdos, Vega envía solo fragmentos relevantes al chat local activo.",
                    AutomationProperties.GetHelpText(option));
                Equal(step == 1 ? model : "", input.Text);
                Equal(step == 2, local.IsChecked);
                Equal(step != 2, input.IsEnabled);
                Equal(step == 1 || step == 2, option.IsChecked);
                if (step == 3) continue;
                input.Text = step == 0 ? model : "";
                local.IsChecked = step == 1;
                option.IsChecked = step < 2;
                Controls(window).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Equal(step == 0 ? model : step == 1 ? "vega://embeddinggemma" : "", SettingsStore.Current.EmbeddingModel);
                Equal(ChatProvider.Magnitude, SettingsStore.Current.Provider);
                Equal("magnitude:small", SettingsStore.Current.MagnitudeModelId);
                Equal("local:small", SettingsStore.Current.OllamaModelId);
                Equal(false, SettingsStore.Current.SaveHistory);
                Equal(false, SettingsStore.Current.UseMemories);
            }
            finally { window.Close(); }
        }
    }

    private static void EnableSearch(bool useMemories = false, string model = "embed:local")
    {
        SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Magnitude, "magnitude:small",
            "local:small", useMemories: useMemories, embeddingModel: model, autoSearch: true);
    }

    private static void AutoSearchRanksBothSources()
    {
        var memories = new MemoryStore(Path.Combine(scratch, "rank", "memories.sqlite3"));
        var history = new HistoryStore(Path.Combine(scratch, "rank", "history.sqlite3"));
        memories.Add("detalle irrelevante");
        memories.Add("prefiere C#");
        var thread = history.CreateThread(ChatProvider.Ollama, "chat", "Proyecto Vega", "Usa WPF");
        int uiThread = Thread.CurrentThread.ManagedThreadId;
        WithOverlay(w =>
        {
            EnableSearch();
            LocalChat.Scorer = (model, query, candidates, token) =>
            {
                Equal(false, Thread.CurrentThread.ManagedThreadId == uiThread);
                Equal("embed:local", model);
                Equal("¿Qué usa Vega?", query);
                Equal("detalle irrelevante|prefiere C#|Proyecto Vega\nUsa WPF", string.Join("|", candidates));
                return Task.FromResult(new[] { .1, .8, .9 });
            };
            Submit(w, "  ¿Qué usa Vega?  ");
            Wait(() => LocalChat.Calls != 0);
            Equal("¿Qué usa Vega?", LocalChat.Question);
            Equal("Magnitude", LocalChat.Provider);
            Equal(SettingsStore.Current.SystemPrompt, LocalChat.System);
            Equal("Historial: Proyecto Vega\nUsa WPF|Recuerdo: prefiere C#", string.Join("|", LocalChat.PersonalMemories));
            History();
            Complete(w, "respuesta");
            Equal(1, LocalChat.Calls);
            Equal(2, memories.List().Length);
            Equal("Proyecto Vega=Usa WPF", SavedTurns(history.ReadThread(thread)));
            SettingsStore.Current.AutoSearch = false;
            Submit(w, "otra consulta");
            History("¿Qué usa Vega?", "respuesta");
            Equal(null, LocalChat.PersonalMemories);
            Equal(1, LocalChat.ScoreCalls);
        }, history, () => memories);
    }

    private static void AutoSearchSkipsOrFailsWithoutMemoryList()
    {
        var memories = new MemoryStore(Path.Combine(scratch, "search-failure", "memories.sqlite3"));
        memories.Add("privado");
        WithOverlay(w =>
        {
            EnableSearch(true, "");
            Submit(w, "sin modelo");
            Equal(null, LocalChat.PersonalMemories);
            Equal(0, LocalChat.ScoreCalls);
            Complete(w, "respuesta");

            EnableSearch(true);
            Submit(w, new string('x', 501));
            Equal(501, LocalChat.Question.Length);
            Equal(null, LocalChat.PersonalMemories);
            Equal(0, LocalChat.ScoreCalls);
            Complete(w, "respuesta");

            LocalChat.Scorer = (m, q, texts, c) => { throw new InvalidOperationException("privado"); };
            Submit(w, "error del buscador");
            Wait(() => LocalChat.Calls == 3);
            Equal(null, LocalChat.PersonalMemories);
            Equal(1, LocalChat.ScoreCalls);
            Equal(true, VisibleText(w, "No se pudo completar la búsqueda automática. Vega continuará sin contexto recuperado."));
            Equal(false, VisibleText(w, "privado"));
            Complete(w, "respuesta");
            Equal(3, LocalChat.Calls);
            Equal("privado", memories.List().Single().Text);
        }, memoryStore: () => memories);
    }

    private static void AutoSearchEmptyResultsWithUnreadableSettings()
    {
        var memories = new MemoryStore(Path.Combine(scratch, "empty-unreadable", "memories.sqlite3"));
        memories.Add("recuerdo no pertinente");
        WithOverlay(w =>
        {
            EnableSearch(true);
            LocalChat.Scorer = (m, q, texts, c) =>
            {
                SettingsStore.Error = new IOException();
                return Task.FromResult(new[] { .1 });
            };
            Submit(w, "consulta sin coincidencias");
            Wait(() => LocalChat.Calls != 0 || VisibleText(w, "No se pudo responder"));
            Equal(1, LocalChat.Calls);
            Equal("consulta sin coincidencias", LocalChat.Question);
            Equal(null, LocalChat.PersonalMemories);
            Equal(false, VisibleText(w, "La búsqueda automática superó los 300 ms. Vega continuará sin contexto recuperado."));
            Complete(w, "respuesta sin contexto");
        }, memoryStore: () => memories);
    }

    private static void AutoSearchDeadline()
    {
        var memories = new MemoryStore(Path.Combine(scratch, "deadline", "memories.sqlite3"));
        memories.Add("no enviar tarde");
        var late = new TaskCompletionSource<double[]>();
        using (var release = new ManualResetEventSlim())
        using (var canceled = new ManualResetEventSlim())
        using (var callbackDone = new ManualResetEventSlim())
        {
            try
            {
                WithOverlay(w =>
                {
                    EnableSearch(true);
                    LocalChat.Scorer = (m, q, texts, token) =>
                    {
                        // Settings were valid at submission but become unreadable during retrieval.
                        SettingsStore.Error = new IOException();
                        token.Register(() => { canceled.Set(); release.Wait(3000); callbackDone.Set(); });
                        return late.Task;
                    };
                    AssertDeadline(w, "buscador lento");
                    Equal(true, SettingsStore.Error is IOException);
                    SettingsStore.Error = null;
                    Equal(1, LocalChat.ScoreCalls);
                    Wait(() => canceled.IsSet);
                    Equal(false, callbackDone.IsSet);
                    late.SetException(new InvalidOperationException("fallo tardío privado"));
                    Complete(w, "respuesta sin búsqueda");
                    Equal(1, LocalChat.Calls);
                    Equal(false, VisibleText(w, "fallo tardío privado"));
                    Equal(null, LocalChat.PersonalMemories);
                }, memoryStore: () => memories);
            }
            finally
            {
                release.Set();
                if (canceled.IsSet) callbackDone.Wait(1000);
                if (!late.Task.IsCompleted) late.SetResult(new[] { 1.0 });
            }
        }
    }

    private static void AutoSearchDeadlineIncludesStore()
    {
        using (var release = new ManualResetEventSlim())
        using (var done = new ManualResetEventSlim())
        {
            try
            {
                WithOverlay(w =>
                {
                    EnableSearch(true);
                    AssertDeadline(w, "almacén lento");
                    Equal(0, LocalChat.ScoreCalls);
                }, memoryStore: () =>
                {
                    release.Wait(3000);
                    done.Set();
                    return new MemoryStore(Path.Combine(scratch, "unused", "memories.sqlite3"));
                });
            }
            finally { release.Set(); done.Wait(1000); }
        }
    }

    private static void AssertDeadline(Overlay w, string question)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Submit(w, question);
        Wait(() => LocalChat.Calls != 0);
        long elapsed = clock.ElapsedMilliseconds;
        Console.WriteLine(question + ": fallback at " + elapsed + " ms");
        Equal(true, elapsed >= 250 && elapsed < 650);
        Equal(question, LocalChat.Question);
        Equal(null, LocalChat.PersonalMemories);
        Equal(true, VisibleText(w, "La búsqueda automática superó los 300 ms. Vega continuará sin contexto recuperado."));
    }

    private static void AutoSearchCancel()
    {
        var memories = new MemoryStore(Path.Combine(scratch, "search-cancel", "memories.sqlite3"));
        memories.Add("no enviar tras cancelar");
        var score = new TaskCompletionSource<double[]>();
        using (var canceled = new ManualResetEventSlim())
        {
            WithOverlay(w =>
            {
                EnableSearch();
                LocalChat.Scorer = (m, q, texts, token) => { token.Register(canceled.Set); return score.Task; };
                Submit(w, "cancelar");
                Wait(() => LocalChat.ScoreCalls == 1);
                FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Wait(() => canceled.IsSet);
                score.SetResult(new[] { 1.0 });
                Equal(true, VisibleText(w, "Respuesta detenida"));
                Equal(0, LocalChat.Calls);
                SettingsStore.Current.AutoSearch = false;
                Submit(w, "reemplazo");
                Complete(w, "respuesta");
                Equal(1, LocalChat.Calls);
                Equal("reemplazo", LocalChat.Question);
                Equal(null, LocalChat.PersonalMemories);

                EnableSearch();
                Submit(w, "Vega, recuerda que no se envía");
                Equal(true, HasMemoryConfirmation(w));
                Equal(1, LocalChat.Calls);
                Equal(1, LocalChat.ScoreCalls);
                Equal("no enviar tras cancelar", memories.List().Single().Text);
            }, memoryStore: () => memories);
        }
    }

    private static void AutoSearchRejectsStaleResults()
    {
        foreach (string change in new[] { "consent", "model", "history", "memory" })
        {
            var memories = new MemoryStore(Path.Combine(scratch, change, "memories.sqlite3"));
            var history = new HistoryStore(Path.Combine(scratch, change, "history.sqlite3"));
            Guid memory = memories.Add("recuerdo obsoleto");
            Guid thread = history.CreateThread(ChatProvider.Ollama, "chat", "historial obsoleto", "respuesta");
            var score = new TaskCompletionSource<double[]>();
            WithOverlay(w =>
            {
                EnableSearch(true);
                LocalChat.Scorer = (m, q, texts, token) => score.Task;
                Submit(w, "consulta");
                Wait(() => LocalChat.ScoreCalls == 1);
                if (change == "consent")
                {
                    var previous = SettingsStore.Current;
                    var disabled = new ChatSettings("Nova", "Breve", previous.Provider, previous.ModelId, "local:small",
                        useMemories: true, embeddingModel: previous.EmbeddingModel);
                    w.SettingsSaved(previous, disabled);
                    w.SettingsSaved(disabled, previous);
                }
                if (change == "model") SettingsStore.Current.EmbeddingModel = "otro";
                if (change == "history") Equal(true, w.DeleteThread(thread));
                if (change == "memory") Equal(true, memories.Edit(memory, "editado"));
                score.SetResult(new[] { 1.0, 1.0 });
                Wait(() => LocalChat.Calls == 1);
                Equal(null, LocalChat.PersonalMemories);
                Equal(false, VisibleText(w, "La búsqueda automática superó los 300 ms. Vega continuará sin contexto recuperado."));
                Complete(w, "respuesta");
                Equal(1, LocalChat.Calls);
            }, history, () => memories);
        }
    }

    private static void AutoSearchRejectsChangedChatEngine()
    {
        const string issue = "La configuración cambió o no se pudo leer. Revisa el modelo activo e inténtalo de nuevo.";
        foreach (string outcome in new[] { "no matches", "failure", "timeout" })
        {
            var memories = new MemoryStore(Path.Combine(scratch, outcome, "memories.sqlite3"));
            var history = new HistoryStore(Path.Combine(scratch, outcome, "history.sqlite3"));
            memories.Add("recuerdo no pertinente");
            var score = new TaskCompletionSource<double[]>();
            try
            {
                WithOverlay(w =>
                {
                    EnableSearch(true);
                    SettingsStore.Current.SaveHistory = true;
                    LocalChat.Scorer = (m, q, texts, token) => score.Task;
                    Submit(w, "consulta para el motor anterior");
                    Wait(() => LocalChat.ScoreCalls == 1);
                    var previous = SettingsStore.Current;
                    SettingsStore.Current = new ChatSettings(previous.AssistantName, previous.ResponseStyle,
                        ChatProvider.Ollama, previous.MagnitudeModelId, previous.OllamaModelId,
                        saveHistory: true, useMemories: true, embeddingModel: previous.EmbeddingModel, autoSearch: true);
                    if (outcome == "no matches") score.SetResult(new[] { .1 });
                    if (outcome == "failure") score.SetException(new InvalidOperationException("fallo sintético"));

                    Wait(() => LocalChat.Calls != 0 || VisibleText(w, issue));
                    if (LocalChat.Calls != 0) throw new Exception(outcome + ": sent to " + LocalChat.Provider);
                    Equal(true, VisibleText(w, "No se pudo responder"));
                    Equal(null, LocalChat.Question);
                    Equal(0, history.ListThreads().Length);
                    Equal("recuerdo no pertinente", memories.List().Single().Text);
                }, history, () => memories);
            }
            finally { score.TrySetResult(new[] { .1 }); }
        }
    }

    private static bool HasMemoryConfirmation(Overlay w)
    {
        return Controls(w).OfType<Button>().Any(b => b.IsVisible && AutomationProperties.GetName(b) == "Guardar recuerdo");
    }

    private static void SetSuggestions(Overlay w, bool enabled)
    {
        var window = SettingsWindow.CreateForCurrentUser();
        window.Saved += w.SettingsSaved;
        var option = Controls(window).OfType<CheckBox>().SingleOrDefault(c =>
            AutomationProperties.GetName(c) == "Sugerir recuerdos");
        Equal(true, option != null);
        Equal(!enabled, option.IsChecked);
        option.IsChecked = enabled;
        Controls(window).OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void AssertCommandPrivate(Overlay w, string previousQuestion, string previousSpeech = null, int previousReplies = 0)
    {
        var input = Controls(w).OfType<TextBox>().Single();
        Equal("", input.Text);
        Equal(false, input.CanUndo);
        Equal(false, input.CanRedo);
        Equal(previousQuestion, LocalChat.Question);
        Equal(previousSpeech, SpeechSynthesizer.Spoken);
        Equal(previousReplies, Controls(w).OfType<Button>().Count(b => b.IsVisible &&
            AutomationProperties.GetName(b) == "Reproducir de nuevo"));
    }

    private static void PressEnter(Overlay w, string text)
    {
        OpenPanel(w);
        var input = Controls(w).OfType<TextBox>().Single();
        input.Text = text;
        input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Enter)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Drain();
    }

    private static string SavedTurns(HistoryThread thread)
    {
        return string.Join("|", thread.Turns.Select(turn => turn.Item1 + "=" + turn.Item2));
    }

    private static void SetHistory(Overlay w, bool saveHistory)
    {
        var previous = SettingsStore.Current;
        var saved = new ChatSettings(previous.AssistantName, previous.ResponseStyle, previous.Provider,
            previous.MagnitudeModelId, previous.OllamaModelId, saveHistory);
        SettingsStore.Current = saved;
        w.SettingsSaved(previous, saved);
    }

    private static void Complete(Overlay w, params string[] deltas)
    {
        foreach (string delta in deltas) LocalChat.Delta(delta);
        LocalChat.Completion.SetResult(true);
        Wait(() => Controls(w).OfType<Button>().Any(b => b.IsVisible &&
            AutomationProperties.GetName(b) == "Detener lectura"));
        Equal(string.Concat(deltas), SpeechSynthesizer.Spoken);
        SpeechSynthesizer.Last.Complete();
        Wait(() => VisibleText(w, "Respuesta disponible"));
    }

    private static void History(params string[] expected)
    {
        Equal(expected.Length, LocalChat.History.Length * 2);
        for (int i = 0; i < LocalChat.History.Length; i++)
        {
            Equal(expected[2 * i], LocalChat.History[i].Item1);
            Equal(expected[2 * i + 1], LocalChat.History[i].Item2);
        }
    }

    private static void AssertControlsFit(Overlay window, params string[] buttonNames)
    {
        Drain();
        var rendered = new Rect(window.RenderSize);
        var buttons = Controls(window).OfType<ButtonBase>().Where(b => b.IsVisible).ToArray();
        var controls = buttonNames.Select(name => name == "Reproducir de nuevo" ? LastReadButton(window) :
            (FrameworkElement)buttons.Single(b => AutomationProperties.GetName(b) == name))
            .Concat(Controls(window).OfType<TextBox>());
        var clipped = new List<string>();
        foreach (var control in controls)
        {
            var bounds = control.TransformToAncestor(window).TransformBounds(new Rect(control.RenderSize));
            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 || !rendered.Contains(bounds))
                clipped.Add(AutomationProperties.GetName(control) + ": " + bounds);
        }
        if (clipped.Count != 0)
            throw new Exception("Controls outside window " + rendered + ": " + string.Join("; ", clipped));
    }

    private static void WithOverlay(Action<Overlay> test, HistoryStore historyStore = null, Func<MemoryStore> memoryStore = null,
        bool expand = true, Func<Window, bool, Task<string>> pickScreen = null,
        Func<Rect[]> workAreas = null, string positionPath = null, Func<Point?> cursorScreenPosition = null,
        Func<long> idleMilliseconds = null, string panelSizePath = null, Action<string> copyText = null)
    {
        LocalChat.Question = null;
        LocalChat.ScreenText = null;
        LocalChat.Completion = null;
        LocalChat.PersonalMemories = null;
        LocalChat.Calls = LocalChat.ScoreCalls = 0;
        LocalChat.Scorer = null;
        SpeechSynthesizer.Spoken = null;
        SettingsStore.Error = null;
        SettingsStore.Current = new ChatSettings("Nova", "Breve", ChatProvider.Ollama, "magnitude:small", "local:small");
        historyStore = historyStore ?? new HistoryStore(Path.Combine(scratch, "unused", "history.sqlite3"));
        var w = new Overlay(historyStore, memoryStore ?? (() => { throw new Exception("Unexpected personal memory store access"); }),
            pickScreen ?? ((window, mode) => { throw new Exception("Unexpected screen selection"); }), workAreas, positionPath,
            cursorScreenPosition ?? (() => null), idleMilliseconds, panelSizePath,
            copyText ?? (text => { throw new Exception("Unexpected clipboard write"); }));
        try
        {
            w.InvokeFrom(new Point(0, 0));
            if (expand) OpenPanel(w);
            test(w);
        }
        finally
        {
            w.Dismiss();
            if (LocalChat.Completion != null) LocalChat.Completion.TrySetCanceled();
            Drain();
        }
    }

    private static void OpenPanel(Overlay w)
    {
        if (!Controls(w).OfType<TextBox>().Single().IsVisible)
            FindButton(w, "Orbe de Vega").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void Submit(Overlay w, string text)
    {
        OpenPanel(w);
        Controls(w).OfType<TextBox>().Single().Text = text;
        FindButton(w, "Enviar pregunta").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drain();
    }

    private static Button LastReadButton(Overlay w)
    {
        return Controls(w).OfType<Button>().Last(b => b.IsVisible && AutomationProperties.GetName(b) == "Reproducir de nuevo");
    }

    private static Button FindButton(Overlay w, string name)
    {
        return Controls(w).OfType<Button>().Single(b => b.IsVisible && AutomationProperties.GetName(b) == name);
    }

    private static bool VisibleText(Window w, string expected)
    {
        return Controls(w).OfType<TextBlock>().Any(t => t.IsVisible && RenderedText(t) == expected);
    }

    // Read rich inlines when Text is unset, without converting ordinary labels to rich text.
    private static string RenderedText(TextBlock block)
    {
        return block.Text.Length != 0 ? block.Text : new TextRange(block.ContentStart, block.ContentEnd).Text;
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            var element = child as DependencyObject;
            if (element != null)
                foreach (var descendant in Controls(element)) yield return descendant;
        }
    }

    private static void Wait(Func<bool> condition, int milliseconds = 1000)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < milliseconds)
        {
            Drain();
            Thread.Sleep(1);
        }
        if (!condition()) throw new Exception("Expected visible overlay output");
    }

    private static void Drain()
    {
        Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), DispatcherPriority.ApplicationIdle);
    }

    private static void Equal(object expected, object actual)
    {
        if (!object.Equals(expected, actual))
            throw new Exception("Expected <" + expected + ">; got <" + actual + ">");
    }
}

// Link-time doubles run the real WPF window without user settings, inference, or audio.
namespace Vega
{
    internal enum ChatProvider { Magnitude, Ollama }

    internal sealed class ChatSettings
    {
        public ChatProvider Provider;
        public string AssistantName, ResponseStyle, MagnitudeModelId, OllamaModelId, EmbeddingModel;
        public bool SaveHistory, UseMemories, SuggestMemories, AutoSearch;
        public string ModelId
        {
            get { return Provider == ChatProvider.Ollama ? OllamaModelId : MagnitudeModelId; }
            set { if (Provider == ChatProvider.Ollama) OllamaModelId = value; else MagnitudeModelId = value; }
        }
        public string SystemPrompt { get { return "Eres " + AssistantName + ".\nEstilo de respuesta: " + ResponseStyle; } }

        public ChatSettings(string name, string style, ChatProvider provider, string magnitude, string ollama,
            bool saveHistory = false, bool useMemories = false, bool suggestMemories = false,
            string embeddingModel = null, bool autoSearch = false)
        {
            AssistantName = name; ResponseStyle = style; Provider = provider;
            MagnitudeModelId = magnitude; OllamaModelId = ollama; SaveHistory = saveHistory; UseMemories = useMemories;
            SuggestMemories = suggestMemories;
            EmbeddingModel = string.IsNullOrWhiteSpace(embeddingModel) ? "" : embeddingModel;
            AutoSearch = autoSearch;
        }
    }

    internal sealed class SettingsStore
    {
        public static ChatSettings Current;
        public static Exception Error;
        public static SettingsStore ForCurrentUser() { return new SettingsStore(); }
        public ChatSettings Load()
        {
            if (Error != null) throw Error;
            return Current;
        }
        public void Save(ChatSettings settings) { Current = settings; }
    }

    internal sealed class LocalChat
    {
        public static string Provider, Model, System, Question, ScreenText;
        public static Tuple<string, string>[] History;
        public static string[] PersonalMemories;
        public static Action<string> Delta;
        public static CancellationToken Token;
        public static TaskCompletionSource<bool> Completion;
        public static int Calls, ScoreCalls;
        public static bool Preview;
        private static bool previewFailureShown;
        public static Func<string, string, string[], CancellationToken, Task<double[]>> Scorer;

        public Task<double[]> ScoreAsync(string model, string query, string[] texts, CancellationToken token)
        {
            Interlocked.Increment(ref ScoreCalls);
            return Scorer(model, query, texts, token);
        }

        public Task StreamAsync(string provider, string model, string systemMessage, string question,
            Action<string> onDelta, CancellationToken token, Tuple<string, string>[] history,
            string[] personalMemories = null, string screenText = null)
        {
            Calls++;
            ScreenText = screenText;
            History = history ?? new Tuple<string, string>[0];
            PersonalMemories = personalMemories;
            Provider = provider; Model = model; System = systemMessage; Question = question;
            Delta = onDelta; Token = token;
            Completion = new TaskCompletionSource<bool>();
            if (Preview)
            {
                if (question == "probar reintento" && !previewFailureShown)
                {
                    previewFailureShown = true;
                    onDelta("Fragmento de demostración que desaparecerá al reintentar.");
                    Completion.SetException(new InvalidOperationException("No se encontró el modelo local de demostración. Comprueba el identificador y reintenta."));
                }
                else
                {
                    onDelta("Esta es una respuesta de demostración. No se llamó a ningún modelo.");
                    Completion.SetResult(true);
                }
            }
            return Completion.Task;
        }
    }
}

namespace System.Speech.Synthesis
{
    internal sealed class SpeechSynthesizer : IDisposable
    {
        public static SpeechSynthesizer Last;
        public static string Spoken;
        public event EventHandler<SpeakCompletedEventArgs> SpeakCompleted;

        public Voice[] GetInstalledVoices() { return new[] { new Voice() }; }
        public void SelectVoice(string name) { }
        public void SpeakAsync(string text) { Last = this; Spoken = text; }
        public void Complete() { SpeakCompleted(this, new SpeakCompletedEventArgs()); }
        public void Dispose() { }
    }

    internal sealed class Voice
    {
        public bool Enabled { get { return true; } }
        public Voice VoiceInfo { get { return this; } }
        public string Name { get { return "Voz de prueba"; } }
        public Globalization.CultureInfo Culture { get { return new Globalization.CultureInfo("es"); } }
    }

    internal sealed class SpeakCompletedEventArgs : EventArgs
    {
        public Exception Error { get { return null; } }
        public bool Cancelled { get { return false; } }
    }
}
