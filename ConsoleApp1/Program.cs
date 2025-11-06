#region Абстракции устройств и способностей

public interface IDevice
{
    string Id { get; }
    string Name { get; }
    string Type { get; } 
    IReadOnlyDictionary<string, object> GetState(); 
}

public interface ISwitchable
{
    bool IsOn { get; }
    Task TurnOnAsync();
    Task TurnOffAsync();
}

public interface ILevel
{
    int Level { get; }              
    Task SetLevelAsync(int level);   
}

public interface ISensor<T>
{
    T Value { get; }
    event EventHandler<T>? Changed; 
}

public interface IDeviceFactory
{
    string DeviceType { get; }
    IDevice Create(Dictionary<string, object> config);
}

#endregion

#region Реализации устройств (примеры)

public sealed class LightBulb : IDevice, ISwitchable, ILevel
{
    public string Id { get; }
    public string Name { get; }
    public string Type => "light";

    public bool IsOn { get; private set; }
    public int Level { get; private set; } 

    public LightBulb(string id, string name, bool isOn = false, int level = 50)
    {
        Id = id; Name = name;
        IsOn = isOn;
        Level = Math.Clamp(level, 0, 100);
    }

    public Task TurnOnAsync() { IsOn = true; return Task.CompletedTask; }
    public Task TurnOffAsync() { IsOn = false; return Task.CompletedTask; }
    public Task SetLevelAsync(int level)
    {
        Level = Math.Clamp(level, 0, 100);
        return Task.CompletedTask;
    }

    public IReadOnlyDictionary<string, object> GetState() => new Dictionary<string, object>
    {
        ["id"] = Id,
        ["name"] = Name,
        ["type"] = Type,
        ["isOn"] = IsOn,
        ["level"] = Level
    };
}

public sealed class SmartPlug : IDevice, ISwitchable
{
    public string Id { get; }
    public string Name { get; }
    public string Type => "plug";
    public bool IsOn { get; private set; }

    public SmartPlug(string id, string name, bool isOn = false)
    { Id = id; Name = name; IsOn = isOn; }

    public Task TurnOnAsync() { IsOn = true; return Task.CompletedTask; }
    public Task TurnOffAsync() { IsOn = false; return Task.CompletedTask; }

    public IReadOnlyDictionary<string, object> GetState() => new Dictionary<string, object>
    {
        ["id"] = Id,
        ["name"] = Name,
        ["type"] = Type,
        ["isOn"] = IsOn
    };
}

public sealed class TemperatureSensor : IDevice, ISensor<double>
{
    public string Id { get; }
    public string Name { get; }
    public string Type => "temp-sensor";

    public double Value { get; private set; }
    public event EventHandler<double>? Changed;

    public TemperatureSensor(string id, string name, double initial = 20.0)
    { Id = id; Name = name; Value = initial; }

    public void Push(double newValue)
    {
        Value = newValue;
        Changed?.Invoke(this, Value);
    }

    public IReadOnlyDictionary<string, object> GetState() => new Dictionary<string, object>
    {
        ["id"] = Id,
        ["name"] = Name,
        ["type"] = Type,
        ["value"] = Value
    };
}

public sealed class Thermostat : IDevice, ISwitchable, ILevel, ISensor<double>
{
    public string Id { get; }
    public string Name { get; }
    public string Type => "thermostat";

    public bool IsOn { get; private set; }
    public int Level { get; private set; } 
    public double Value { get; private set; } 

    public event EventHandler<double>? Changed;

    public Thermostat(string id, string name, int target = 22, double initial = 20)
    {
        Id = id; Name = name;
        Level = Math.Clamp(target, 5, 35);
        Value = initial;
        IsOn = false;
    }

    public Task TurnOnAsync() { IsOn = true; return Task.CompletedTask; }
    public Task TurnOffAsync() { IsOn = false; return Task.CompletedTask; }
    public Task SetLevelAsync(int level) { Level = Math.Clamp(level, 5, 35); return Task.CompletedTask; }

    public void Push(double current)
    {
        Value = current;
        Changed?.Invoke(this, Value);
    }

    public IReadOnlyDictionary<string, object> GetState() => new Dictionary<string, object>
    {
        ["id"] = Id,
        ["name"] = Name,
        ["type"] = Type,
        ["isOn"] = IsOn,
        ["target"] = Level,
        ["current"] = Value
    };
}

#endregion

#region Фабрики устройств (расширяемость)

public sealed class LightFactory : IDeviceFactory
{
    public string DeviceType => "light";
    public IDevice Create(Dictionary<string, object> cfg)
    {
        return new LightBulb(
            id: cfg["id"].ToString()!,
            name: cfg.GetValueOrDefault("name", "Light").ToString()!,
            isOn: Convert.ToBoolean(cfg.GetValueOrDefault("isOn", false)),
            level: Convert.ToInt32(cfg.GetValueOrDefault("level", 50))
        );
    }
}

public sealed class PlugFactory : IDeviceFactory
{
    public string DeviceType => "plug";
    public IDevice Create(Dictionary<string, object> cfg)
    {
        return new SmartPlug(
            id: cfg["id"].ToString()!,
            name: cfg.GetValueOrDefault("name", "Plug").ToString()!,
            isOn: Convert.ToBoolean(cfg.GetValueOrDefault("isOn", false))
        );
    }
}

public sealed class TempSensorFactory : IDeviceFactory
{
    public string DeviceType => "temp-sensor";
    public IDevice Create(Dictionary<string, object> cfg)
    {
        return new TemperatureSensor(
            id: cfg["id"].ToString()!,
            name: cfg.GetValueOrDefault("name", "TempSensor").ToString()!,
            initial: Convert.ToDouble(cfg.GetValueOrDefault("value", 20.0))
        );
    }
}

public sealed class ThermostatFactory : IDeviceFactory
{
    public string DeviceType => "thermostat";
    public IDevice Create(Dictionary<string, object> cfg)
    {
        return new Thermostat(
            id: cfg["id"].ToString()!,
            name: cfg.GetValueOrDefault("name", "Thermostat").ToString()!,
            target: Convert.ToInt32(cfg.GetValueOrDefault("target", 22)),
            initial: Convert.ToDouble(cfg.GetValueOrDefault("current", 20.0))
        );
    }
}

#endregion

#region Хаб: реестр устройств, централизованное управление, сцены

public sealed class SmartHub
{
    private readonly Dictionary<string, IDevice> _devices = new();
    private readonly Dictionary<string, IDeviceFactory> _factories = new();
    private readonly Dictionary<string, Scene> _scenes = new();

    public IEnumerable<IDevice> Devices => _devices.Values;

    public void RegisterFactory(IDeviceFactory factory) => _factories[factory.DeviceType] = factory;

    public IDevice AddDevice(Dictionary<string, object> config)
    {
        var type = config["type"].ToString()!;
        if (!_factories.TryGetValue(type, out var factory))
            throw new InvalidOperationException($"Factory for type '{type}' not found");
        var device = factory.Create(config);
        _devices[device.Id] = device;
        return device;
    }

    public T? GetCapability<T>(string deviceId) where T : class
        => _devices.TryGetValue(deviceId, out var d) ? d as T : null;

    public IDevice? GetDevice(string deviceId)
        => _devices.TryGetValue(deviceId, out var d) ? d : null;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> GetAllStates()
        => _devices.Values.ToDictionary(d => d.Id, d => d.GetState());

    public void RegisterScene(Scene scene) => _scenes[scene.Name] = scene;

    public Task RunSceneAsync(string name)
    {
        if (!_scenes.TryGetValue(name, out var scene))
            throw new InvalidOperationException($"Scene '{name}' not found");
        return scene.RunAsync(this);
    }
}

#endregion

#region Автоматизация: триггеры, действия, правила

public interface IAction
{
    Task ExecuteAsync(SmartHub hub);
}

public sealed class TurnOnAction : IAction
{
    public string DeviceId { get; }
    public TurnOnAction(string deviceId) => DeviceId = deviceId;
    public async Task ExecuteAsync(SmartHub hub)
    {
        var sw = hub.GetCapability<ISwitchable>(DeviceId)
                 ?? throw new InvalidOperationException($"Device '{DeviceId}' is not switchable");
        await sw.TurnOnAsync();
    }
}

public sealed class TurnOffAction : IAction
{
    public string DeviceId { get; }
    public TurnOffAction(string deviceId) => DeviceId = deviceId;
    public async Task ExecuteAsync(SmartHub hub)
    {
        var sw = hub.GetCapability<ISwitchable>(DeviceId)
                 ?? throw new InvalidOperationException($"Device '{DeviceId}' is not switchable");
        await sw.TurnOffAsync();
    }
}

public sealed class SetLevelAction : IAction
{
    public string DeviceId { get; }
    public int Level { get; }
    public SetLevelAction(string deviceId, int level) { DeviceId = deviceId; Level = level; }
    public async Task ExecuteAsync(SmartHub hub)
    {
        var lvl = hub.GetCapability<ILevel>(DeviceId)
                 ?? throw new InvalidOperationException($"Device '{DeviceId}' has no level capability");
        await lvl.SetLevelAsync(Level);
    }
}

public enum ThresholdOp { Greater, Less, GreaterOrEqual, LessOrEqual }

public sealed class SensorThresholdTrigger<T> where T : IComparable<T>
{
    private readonly Func<T> _getter;
    private readonly ThresholdOp _op;
    private readonly T _threshold;

    public SensorThresholdTrigger(Func<T> getter, ThresholdOp op, T threshold)
    { _getter = getter; _op = op; _threshold = threshold; }

    public bool IsFired()
    {
        var v = _getter();
        return _op switch
        {
            ThresholdOp.Greater => v.CompareTo(_threshold) > 0,
            ThresholdOp.Less => v.CompareTo(_threshold) < 0,
            ThresholdOp.GreaterOrEqual => v.CompareTo(_threshold) >= 0,
            ThresholdOp.LessOrEqual => v.CompareTo(_threshold) <= 0,
            _ => false
        };
    }
}

public sealed class Rule
{
    public string Name { get; }
    private readonly Func<bool> _trigger;
    private readonly List<IAction> _actions;

    public Rule(string name, Func<bool> trigger, IEnumerable<IAction> actions)
    {
        Name = name; _trigger = trigger; _actions = actions.ToList();
    }

    public bool TryFire(out IEnumerable<IAction> actions)
    {
        if (_trigger())
        {
            actions = _actions;
            return true;
        }
        actions = Enumerable.Empty<IAction>();
        return false;
    }
}

public sealed class RuleEngine
{
    private readonly SmartHub _hub;
    private readonly List<Rule> _rules = new();

    public RuleEngine(SmartHub hub) => _hub = hub;

    public void Add(Rule rule) => _rules.Add(rule);

    public async Task EvaluateAsync()
    {
        foreach (var r in _rules)
        {
            if (r.TryFire(out var actions))
            {
                foreach (var a in actions)
                    await a.ExecuteAsync(_hub);
            }
        }
    }
}

#endregion

#region Сцены

public sealed class Scene
{
    public string Name { get; }
    private readonly List<IAction> _steps = new();

    public Scene(string name) => Name = name;

    public Scene Do(IAction action) { _steps.Add(action); return this; }

    public async Task RunAsync(SmartHub hub)
    {
        foreach (var a in _steps)
            await a.ExecuteAsync(hub);
    }
}

#endregion

public static class Program
{
    public static async Task Main()
    {
        var hub = new SmartHub();
        hub.RegisterFactory(new LightFactory());
        hub.RegisterFactory(new PlugFactory());
        hub.RegisterFactory(new TempSensorFactory());
        hub.RegisterFactory(new ThermostatFactory());

        var light = hub.AddDevice(new Dictionary<string, object>
        {
            ["type"] = "light",
            ["id"] = "light.living",
            ["name"] = "Люстра гостиная",
            ["level"] = 30
        });

        var plugFan = hub.AddDevice(new Dictionary<string, object>
        {
            ["type"] = "plug",
            ["id"] = "plug.fan",
            ["name"] = "Вентилятор"
        });

        var tSensor = (TemperatureSensor)hub.AddDevice(new Dictionary<string, object>
        {
            ["type"] = "temp-sensor",
            ["id"] = "sensor.room",
            ["name"] = "Датчик комнаты",
            ["value"] = 24.5
        });

        var thermostat = (Thermostat)hub.AddDevice(new Dictionary<string, object>
        {
            ["type"] = "thermostat",
            ["id"] = "thermo.1",
            ["name"] = "Термостат",
            ["target"] = 22,
            ["current"] = 20.0
        });

        hub.RegisterScene(new Scene("evening")
            .Do(new TurnOnAction("light.living"))
            .Do(new SetLevelAction("light.living", 60)));

        var engine = new RuleEngine(hub);
        var hotTrigger = new SensorThresholdTrigger<double>(() => tSensor.Value, ThresholdOp.Greater, 26.0);
        engine.Add(new Rule(
            name: "CoolDownIfHot",
            trigger: () => hotTrigger.IsFired(),
            actions: new IAction[] { new TurnOnAction("plug.fan") }));

        var coolTrigger = new SensorThresholdTrigger<double>(() => tSensor.Value, ThresholdOp.LessOrEqual, 23.0);
        engine.Add(new Rule(
            name: "StopFanIfCool",
            trigger: () => coolTrigger.IsFired(),
            actions: new IAction[] { new TurnOffAction("plug.fan") }));

        PrintStates("Initial", hub);

        await hub.RunSceneAsync("evening");
        PrintStates("After 'evening' scene", hub);

        tSensor.Push(27.2);
        await engine.EvaluateAsync();
        PrintStates("After temp = 27.2°C", hub);

        tSensor.Push(22.8);
        await engine.EvaluateAsync();
        PrintStates("After temp = 22.8°C", hub);

        var lvl = hub.GetCapability<ILevel>("thermo.1");
        if (lvl != null) await lvl.SetLevelAsync(24);
        PrintStates("After thermostat target = 24°C", hub);
    }

    private static void PrintStates(string title, SmartHub hub)
    {
        Console.WriteLine($"\n=== {title} ===");
        foreach (var d in hub.Devices)
        {
            var state = d.GetState();
            var pairs = string.Join(", ", state.Select(kv => $"{kv.Key}:{kv.Value}"));
            Console.WriteLine($"[{d.Type}] {d.Name} -> {pairs}");
        }
    }
}