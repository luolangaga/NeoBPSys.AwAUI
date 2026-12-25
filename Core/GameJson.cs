using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Models.ScoreSystem;

namespace neo_bpsys_wpf.Core;

[JsonSourceGenerationOptions(UseStringEnumConverter = true, WriteIndented = true,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Game))]
[JsonSerializable(typeof(Team))]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(MatchScoreState))]
[JsonSerializable(typeof(Dictionary<string,Character>))]
[JsonSerializable(typeof(List<Game>))]
public partial class GameJsonContext : JsonSerializerContext { }

/// <summary>Source-generated serializers preserve upstream field names and enum strings.</summary>
public static class GameJson
{
    public static Game ReadGame(string json) => JsonSerializer.Deserialize(json,GameJsonContext.Default.Game) ?? throw new JsonException("Missing game.");
    public static string WriteGame(Game game) => JsonSerializer.Serialize(game,GameJsonContext.Default.Game);
    public static Team ReadTeam(string json) => JsonSerializer.Deserialize(json,GameJsonContext.Default.Team) ?? throw new JsonException("Missing team.");
    public static string WriteTeam(Team team) => JsonSerializer.Serialize(team,GameJsonContext.Default.Team);
    public static Dictionary<string,Character> ReadCharacters(string json) =>
        JsonSerializer.Deserialize(json,GameJsonContext.Default.DictionaryStringCharacter) ?? throw new JsonException("Missing character catalog.");
    public static Settings ReadSettings(string json) => JsonSerializer.Deserialize(json,GameJsonContext.Default.Settings) ?? throw new JsonException("Missing settings.");
    public static string WriteSettings(Settings settings) => JsonSerializer.Serialize(settings,GameJsonContext.Default.Settings);
    public static MatchScoreState ReadScore(string json) => JsonSerializer.Deserialize(json,GameJsonContext.Default.MatchScoreState) ?? throw new JsonException("Missing score.");
    public static string WriteScore(MatchScoreState score) => JsonSerializer.Serialize(score,GameJsonContext.Default.MatchScoreState);
}
