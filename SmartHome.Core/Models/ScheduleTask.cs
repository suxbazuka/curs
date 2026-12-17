namespace SmartHome.Core.Models;

public sealed class ScheduleTask
{
    private string _name = string.Empty;
    private DateTime _executeAt;
    private Action? _action;

    public ScheduleTask(string name, DateTime executeAt, Action action)
    {
        Name = name;
        ExecuteAt = executeAt;
        Action = action;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        private set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Название задачи не может быть пустым.", nameof(value));
            }

            _name = value.Trim();
        }
    }

    public DateTime ExecuteAt
    {
        get => _executeAt;
        private set
        {
            if (value == default)
            {
                throw new ArgumentException("Время выполнения задачи не задано.", nameof(value));
            }

            _executeAt = value;
        }
    }

    public bool IsCompleted { get; private set; }

    public Action? Action
    {
        get => _action;
        private set => _action = value ?? throw new ArgumentNullException(nameof(value));
    }

    public bool TryExecute(DateTime currentTime)
    {
        if (IsCompleted || currentTime < ExecuteAt)
        {
            return false;
        }

        Action?.Invoke();
        IsCompleted = true;
        return true;
    }
}
