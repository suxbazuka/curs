using System.Text.Json;
using System.IO;
using SmartHome.Core.Events;
using SmartHome.Core.Models;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace SmartHome.UI.Services;

public sealed class TelegramBotService : IDisposable
{
    private readonly SmartHomeHub _hub;
    private readonly TelegramBotClient? _bot;
    private CancellationTokenSource? _cancellationTokenSource;
    private readonly Dictionary<long, Guid> _authorizedChats = new();
    private readonly object _authorizationLock = new();
    private bool _disposed;

    public TelegramBotService(SmartHomeHub hub, string configurationPath)
    {
        _hub = hub;
        string token = LoadToken(configurationPath);
        if (!string.IsNullOrWhiteSpace(token))
        {
            _bot = new TelegramBotClient(token);
            _hub.OnEmergencyAlert += HubEmergencyAlert;
        }
    }

    public bool IsConfigured => _bot != null;
    public event Action<string>? OnLog;

    public void Start()
    {
        if (_bot == null || _cancellationTokenSource != null) return;
        try
        {
            _cancellationTokenSource = new CancellationTokenSource();
            ReceiverOptions options = new() { AllowedUpdates = Array.Empty<UpdateType>() };
            _bot.StartReceiving(HandleUpdateAsync, HandleErrorAsync, options, _cancellationTokenSource.Token);
            OnLog?.Invoke("Telegram-бот запущен");
        }
        catch (Exception exception)
        {
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
            OnLog?.Invoke($"Telegram недоступен, автономный режим: {exception.Message}");
        }
    }

    public void Stop()
    {
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
    }

    private async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken cancellationToken)
    {
        if (update.CallbackQuery != null)
        {
            long chatId = update.CallbackQuery.Message?.Chat.Id ?? 0;
            if (!IsAuthorized(chatId))
            {
                await bot.AnswerCallbackQuery(update.CallbackQuery.Id, "Сначала привяжите этот чат к дому.", cancellationToken: cancellationToken);
                return;
            }
            await bot.AnswerCallbackQuery(update.CallbackQuery.Id, cancellationToken: cancellationToken);
            string action = update.CallbackQuery.Data ?? "";
            await HandleActionAsync(action, chatId, cancellationToken);
            if (action.StartsWith("toggle:", StringComparison.Ordinal))
            {
                Guid.TryParse(action[7..], out Guid deviceId);
                SmartDevice? device = _hub.FindDevice(deviceId);
                if (device != null) await SendRoomDevicesAsync(chatId, FindRoomName(deviceId), cancellationToken);
            }
            return;
        }
        if (update.Message?.Text != null)
        {
            long chatId = update.Message.Chat.Id;
            if (update.Message.Text.StartsWith("/link ", StringComparison.OrdinalIgnoreCase))
            {
                string value = update.Message.Text[6..].Trim();
                if (Guid.TryParse(value, out Guid houseId) && houseId == _hub.HouseId)
                {
                    lock (_authorizationLock)
                    {
                        _authorizedChats[chatId] = houseId;
                    }
                    await SendTextAsync(chatId, "Дом успешно привязан к этому Telegram-чату.", cancellationToken);
                }
                else
                {
                    await SendTextAsync(chatId, "Неверный ID дома. Используйте ID из приложения.", cancellationToken);
                }
                return;
            }
            if (!IsAuthorized(chatId))
            {
                await SendTextAsync(chatId, "Для привязки отправьте /link ID_ДОМА. ID показан в WPF.", cancellationToken);
                return;
            }
            await SendMainMenuAsync(chatId, cancellationToken);
        }
    }

    private Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken cancellationToken)
    {
        OnLog?.Invoke($"Telegram недоступен, автономный режим: {exception.Message}");
        return Task.CompletedTask;
    }

    private async Task HandleActionAsync(string action, long chatId, CancellationToken cancellationToken)
    {
        if (_bot == null || !IsAuthorized(chatId)) return;
        if (action == "status") await SendStatusAsync(chatId, cancellationToken);
        else if (action == "rooms") await SendRoomsAsync(chatId, cancellationToken);
        else if (action == "away") { _hub.ApplyAwayMode(); await SendMainMenuAsync(chatId, cancellationToken); }
        else if (action == "night") { _hub.ApplyNightMode(); await SendMainMenuAsync(chatId, cancellationToken); }
        else if (action == "modes") await SendModesAsync(chatId, cancellationToken);
        else if (action == "timers") await SendTextAsync(chatId, "Раздел таймеров готов к подключению к планировщику.", cancellationToken);
        else if (action.StartsWith("room:", StringComparison.Ordinal)) await SendRoomDevicesAsync(chatId, action[5..], cancellationToken);
        else if (action.StartsWith("toggle:", StringComparison.Ordinal)) { ToggleDevice(action[7..]); await SendRoomsAsync(chatId, cancellationToken); }
        else await SendMainMenuAsync(chatId, cancellationToken);
    }

    private async Task SendMainMenuAsync(long chatId, CancellationToken cancellationToken)
    {
        InlineKeyboardMarkup keyboard = new(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("Статус дома", "status") },
            new[] { InlineKeyboardButton.WithCallbackData("Комнаты и устройства", "rooms") },
            new[] { InlineKeyboardButton.WithCallbackData("Режимы", "modes") },
            new[] { InlineKeyboardButton.WithCallbackData("Таймеры", "timers") }
        });
        await _bot!.SendMessage(chatId, "Умный дом — главное меню", replyMarkup: keyboard, cancellationToken: cancellationToken);
    }

    private async Task SendStatusAsync(long chatId, CancellationToken cancellationToken)
    {
        string text = $"Расход: {_hub.TotalEnergyKwh:0.000} кВт·ч\nОхрана: {(_hub.IsSecurityArmed ? "включена" : "выключена")}\nКомнат: {_hub.Rooms.Count}";
        await SendTextAsync(chatId, text, cancellationToken);
    }

    private async Task SendRoomsAsync(long chatId, CancellationToken cancellationToken)
    {
        List<InlineKeyboardButton[]> rows = new();
        for (int i = 0; i < _hub.Rooms.Count; i++)
        {
            Room room = _hub.Rooms[i];
            rows.Add(new[] { InlineKeyboardButton.WithCallbackData(room.Name, $"room:{room.Name}") });
        }
        await _bot!.SendMessage(chatId, "Выберите комнату:", replyMarkup: new InlineKeyboardMarkup(rows), cancellationToken: cancellationToken);
    }

    private async Task SendRoomDevicesAsync(long chatId, string roomName, CancellationToken cancellationToken)
    {
        Room? room = FindRoom(roomName);
        if (room == null) return;
        List<InlineKeyboardButton[]> rows = new();
        for (int i = 0; i < room.Devices.Count; i++)
        {
            SmartDevice device = room.Devices[i];
            rows.Add(new[] { InlineKeyboardButton.WithCallbackData($"{device.Name} — {GetStatus(device)}", $"toggle:{device.Id}") });
        }
        await _bot!.SendMessage(chatId, room.Name, replyMarkup: new InlineKeyboardMarkup(rows), cancellationToken: cancellationToken);
    }

    private async Task SendModesAsync(long chatId, CancellationToken cancellationToken)
    {
        InlineKeyboardMarkup keyboard = new(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("Я ушёл", "away") },
            new[] { InlineKeyboardButton.WithCallbackData("Ночь", "night") }
        });
        await _bot!.SendMessage(chatId, "Выберите режим:", replyMarkup: keyboard, cancellationToken: cancellationToken);
    }

    private async Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        if (_bot != null) await _bot.SendMessage(chatId, text, cancellationToken: cancellationToken);
    }

    private void ToggleDevice(string id)
    {
        if (!Guid.TryParse(id, out Guid deviceId)) return;
        _hub.ToggleDevice(deviceId);
    }

    private void HubEmergencyAlert(object? sender, EmergencyAlertEventArgs e)
    {
        if (_bot == null) return;
        List<long> authorizedChats = new();
        lock (_authorizationLock)
        {
            foreach (KeyValuePair<long, Guid> authorization in _authorizedChats)
            {
                if (authorization.Value == _hub.HouseId) authorizedChats.Add(authorization.Key);
            }
        }
        for (int i = 0; i < authorizedChats.Count; i++) _ = SendEmergencyMessageAsync(authorizedChats[i], e.Message);
    }

    private async Task SendEmergencyMessageAsync(long chatId, string message)
    {
        try
        {
            await _bot!.SendMessage(chatId, $"ТРЕВОГА: {message}");
        }
        catch (Exception exception)
        {
            OnLog?.Invoke($"Не удалось отправить тревогу в Telegram: {exception.Message}");
        }
    }

    private bool IsAuthorized(long chatId)
    {
        lock (_authorizationLock)
        {
            return _authorizedChats.TryGetValue(chatId, out Guid houseId) && houseId == _hub.HouseId;
        }
    }

    private Room? FindRoom(string name)
    {
        for (int i = 0; i < _hub.Rooms.Count; i++) if (_hub.Rooms[i].Name == name) return _hub.Rooms[i];
        return null;
    }

    private string FindRoomName(Guid deviceId)
    {
        for (int i = 0; i < _hub.Rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _hub.Rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j].Id == deviceId) return _hub.Rooms[i].Name;
            }
        }
        return string.Empty;
    }

    private SmartDevice? FindDevice(Guid id)
    {
        for (int i = 0; i < _hub.Rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _hub.Rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++) if (devices[j].Id == id) return devices[j];
        }
        return null;
    }

    private static string GetStatus(SmartDevice device)
    {
        if (device is SmartLock smartLock) return smartLock.IsLocked ? "закрыт" : "открыт";
        if (device is SecuritySystem securitySystem) return securitySystem.IsArmed ? "охрана включена" : "охрана выключена";
        if (device is SmartHome.Core.Contracts.ISwitchable switchable) return switchable.IsOn ? "вкл" : "выкл";
        return device.GetType().Name;
    }

    private static string LoadToken(string path)
    {
        string configurationPath = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        if (!File.Exists(configurationPath)) return string.Empty;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(configurationPath));
            if (document.RootElement.TryGetProperty("Telegram", out JsonElement telegram) && telegram.TryGetProperty("BotToken", out JsonElement token)) return token.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
        }
        return string.Empty;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        if (_bot != null) _hub.OnEmergencyAlert -= HubEmergencyAlert;
    }
}
