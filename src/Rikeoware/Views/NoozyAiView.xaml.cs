using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rikeoware.Ai.Contracts;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class NoozyAiView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private CancellationTokenSource? _requestCancellation;
    private bool _busy;

    public ObservableCollection<ChatMessageViewModel> Messages { get; } = [];
    public ObservableCollection<RecommendationViewModel> Recommendations { get; } = [];

    public NoozyAiView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        DataContext = this;
        Messages.Add(new ChatMessageViewModel("Noozy AI", "Posso explicar ajustes do Rikeoware e sugerir mudanças seguras para FPS e gráficos. Nada é aplicado sem sua confirmação."));
        Unloaded += NoozyAiView_Unloaded;
    }

    private async void Send_Click(object sender, RoutedEventArgs e) => await SendCurrentMessageAsync();

    private async void Suggestion_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string suggestion || _busy) return;
        MessageInput.Text = suggestion;
        MessageInput.CaretIndex = MessageInput.Text.Length;
        await SendCurrentMessageAsync();
    }

    private void AutoTune_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var prompt = _services.Hardware.BuildAutoTunePrompt();
        AskPrompt(prompt);
    }

    public async void AskPrompt(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt) || _busy) return;
        MessageInput.Text = prompt;
        MessageInput.CaretIndex = MessageInput.Text.Length;
        await SendCurrentMessageAsync();
    }

    private void MessageInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        e.Handled = true;
        _ = SendCurrentMessageAsync();
    }

    private async Task SendCurrentMessageAsync()
    {
        if (_busy) return;
        var message = MessageInput.Text.Trim();
        if (message.Length == 0) return;
        if (message.Length > 2000)
        {
            SetStatus("Mensagem muito longa");
            _status("A mensagem deve ter no máximo 2000 caracteres.");
            return;
        }

        var history = Messages.Skip(1).Select(item => new NoozyAiChatMessage { Role = item.IsUser ? "user" : "assistant", Content = item.Content }).ToList();
        Messages.Add(new ChatMessageViewModel("Você", message, true));
        while (Messages.Count > 41) Messages.RemoveAt(1);
        MessageInput.Clear();
        SuggestionPanel.Visibility = Visibility.Collapsed;
        SetBusy(true);
        _requestCancellation?.Dispose();
        _requestCancellation = new CancellationTokenSource();
        try
        {
            var result = await _services.NoozyAi.SendAsync(message, history, "noozy-ai", _requestCancellation.Token);
            if (result.IsCancelled)
            {
                SetStatus("Pronto");
                return;
            }
            if (!result.IsSuccess || result.Response is null)
            {
                Messages.Add(new ChatMessageViewModel("Noozy AI", result.Message));
                SetStatus(result.Code is "daily_limit" or "rate_limit" ? "Limite atingido" : "AI indisponível");
                _status(result.Message);
                return;
            }

            Messages.Add(new ChatMessageViewModel("Noozy AI", string.IsNullOrWhiteSpace(result.Response.Message) ? "Não encontrei uma explicação útil para esse pedido." : result.Response.Message, isUser: false, executedSkills: result.Response.ExecutedSkills));
            Recommendations.Clear();
            foreach (var change in result.Response.Changes)
            {
                var definition = NoozyAiCatalog.Settings.FirstOrDefault(item => item.Id.Equals(change.SettingId, StringComparison.OrdinalIgnoreCase));
                var flagDef = NoozyAiCatalog.SupportedFlags.FirstOrDefault(item => item.Id.Equals(change.SettingId, StringComparison.OrdinalIgnoreCase));
                var displayName = definition?.DisplayName ?? flagDef?.Name ?? change.SettingId;
                Recommendations.Add(new RecommendationViewModel(change, displayName));
            }
            RecommendationPanel.Visibility = Recommendations.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var quotaText = result.IsLocalFallback
                ? "Motor Local Ativo"
                : (result.Response.RemainingToday >= 0 ? $"Online · {result.Response.RemainingToday}/20 msgs hoje" : "Online");
            SetStatus(quotaText);
            _status(result.IsLocalFallback ? "Resposta gerada pelo Motor Local do Rikeoware." : "Resposta recebida da Noozy AI.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            Messages.Add(new ChatMessageViewModel("Noozy AI", "Não foi possível concluir a solicitação agora. Verifique se o backend está disponível."));
            SetStatus("AI indisponível");
            _status("Não foi possível conectar à Noozy AI.");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ApplyRecommendations_Click(object sender, RoutedEventArgs e)
    {
        var result = _services.NoozyAi.ApplyRecommendations(Recommendations.Select(item => item.Recommendation));
        _status(result.Message);
        Messages.Add(new ChatMessageViewModel("Noozy AI", result.Success ? result.Message : "Falha ao aplicar recomendações."));
        if (result.Success) DismissRecommendations_Click(sender, e);
    }

    private void DismissRecommendations_Click(object sender, RoutedEventArgs e)
    {
        Recommendations.Clear();
        RecommendationPanel.Visibility = Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SendButton.IsEnabled = !busy;
        MessageInput.IsEnabled = !busy;
        BusyText.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = busy ? "Consultando…" : StatusText.Text;
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private void NoozyAiView_Unloaded(object sender, RoutedEventArgs e)
    {
        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        _requestCancellation = null;
    }
}

public sealed class ChatMessageViewModel
{
    public ChatMessageViewModel(string roleLabel, string content, bool isUser = false, IEnumerable<NoozyAiExecutedSkill>? executedSkills = null)
    {
        RoleLabel = roleLabel;
        Content = content;
        IsUser = isUser;
        if (executedSkills != null)
        {
            ExecutedSkills.AddRange(executedSkills);
        }
    }
    public string RoleLabel { get; }
    public string Content { get; }
    public bool IsUser { get; }
    public List<NoozyAiExecutedSkill> ExecutedSkills { get; } = [];
    public bool HasExecutedSkills => ExecutedSkills.Count > 0;
}

public sealed class RecommendationViewModel
{
    public RecommendationViewModel(NoozyAiRecommendation recommendation, string displayName)
    {
        Recommendation = recommendation;
        DisplayName = displayName;
        Summary = $"{recommendation.Value.ToString()} — {recommendation.Reason}";
    }
    public NoozyAiRecommendation Recommendation { get; }
    public string DisplayName { get; }
    public string Summary { get; }
}
