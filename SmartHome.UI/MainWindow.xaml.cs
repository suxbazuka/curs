using System.Windows;
using SmartHome.Core.Models;
using SmartHome.Core.Repositories;
using SmartHome.UI.Services;
using SmartHome.UI.ViewModels;

namespace SmartHome.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly TelegramBotService _telegramBotService;

    public MainWindow()
    {
        InitializeComponent();
        string databasePath = System.IO.Path.Combine(AppContext.BaseDirectory, "smarthome.db");
        SqliteDeviceRepository repository = new(databasePath);
        SmartHomeHub hub = new(repository);
        _viewModel = new MainViewModel(hub);
        _telegramBotService = new TelegramBotService(hub, "appsettings.json");
        _telegramBotService.OnLog += _viewModel.Log;
        DataContext = _viewModel;
        Loaded += MainWindowLoaded;
        Closing += MainWindowClosing;
    }

    private void MainWindowLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.Start();
        _telegramBotService.Start();
        _viewModel.Log(_telegramBotService.IsConfigured ? "Telegram-бот подключён" : "Telegram-бот не настроен: токен отсутствует");
    }

    private async void MainWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _telegramBotService.OnLog -= _viewModel.Log;
        _telegramBotService.Dispose();
        await _viewModel.StopAsync();
        _viewModel.Dispose();
    }
}
