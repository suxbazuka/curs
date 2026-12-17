namespace SmartHome.Core.Models;

public enum ScenarioType
{
    Away,
    Night,
    IntrusionSimulation,
    WaterLeakSimulation,
    VoltageSpikeSimulation
}

public sealed class Scenario
{
    private string _name;

    public Scenario(string name, ScenarioType type)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Название сценария не может быть пустым.", nameof(name));
        }
        _name = name.Trim();
        Type = type;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string Name => _name;
    public ScenarioType Type { get; }
}
