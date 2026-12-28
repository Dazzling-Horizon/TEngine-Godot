using System.IO;
using GameConfig;
using TEngine;

namespace GameLogic;

/// <summary>Only the game layer knows its generated schema and required IDs.</summary>
public sealed class ConfigSystem
{
    public const int HarborId = 1001;
    public const int RangeId = 1002;
    public static ConfigSystem Instance { get; } = new();
    private Tables? _tables;
    private ConfigSystem() { }

    public Tables Tables => _tables ?? Load();

    public Tables Load()
    {
        var next = LubanReader.Load("res://Game/Config/Data", read => new Tables(read),
            GameModule.Resource.DefaultPackage.ResolvePath);
        foreach (int id in new[] { HarborId, RangeId })
        {
            var row = next.TbStation.GetOrDefault(id)
                ?? throw new InvalidDataException($"TbStation 缺少必要的场景 ID {id}。");
            if (row.EnergyPerClick is < 1 or > 99 || string.IsNullOrWhiteSpace(row.Title)
                || string.IsNullOrWhiteSpace(row.TravelLabel) || string.IsNullOrWhiteSpace(row.Scene))
                throw new InvalidDataException($"TbStation 场景 {id} 的采集数值或必填字段无效。");
            GameModule.Resource.Validate(row.Scene);
        }
        // A failed reload must not replace the last usable set of tables.
        return _tables = next;
    }

    public void Clear() => _tables = null;
}
