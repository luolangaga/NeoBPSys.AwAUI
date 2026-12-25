using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
namespace NeoBPSys.AwAUI;
// Original MapBpPageViewModel BanMap/GlobalDisableMap semantics; keeps v1 last-ban projection consistent.
internal sealed class MapBpOperations
{
    readonly List<Map> sequence=[];
    void Synchronize(Game game)
    {
        sequence.RemoveAll(m=>!game.MapV2Dictionary.TryGetValue(m.ToString(),out var map)||!map.IsBanned);
        foreach(var map in game.MapV2Dictionary.Values.Where(m=>m.IsBanned&&m.MapName.HasValue))if(!sequence.Contains(map.MapName!.Value))sequence.Add(map.MapName.Value);
        if(game.BannedMap is {} last&&sequence.Remove(last))sequence.Add(last);
    }
    public bool Pick(Game game,Map? name,Team team)
    {
        if(name is {} key&&(!game.MapV2Dictionary.TryGetValue(key.ToString(),out var map)||!map.CanBePicked))return false;
        game.PickMap(name,team);game.PickedMap=name;return true;
    }
    public bool Ban(Game game,Map? name,bool isBanned,Team team)
    {
        if(name is not {} key||!game.MapV2Dictionary.TryGetValue(key.ToString(),out var map)||!map.CanBeBanned)return false;
        Synchronize(game);
        map.IsBanned=isBanned;map.OperationTeam=isBanned?team:null;
        sequence.Remove(key);if(isBanned)sequence.Add(key);game.BannedMap=sequence.Count>0?sequence[^1]:null;return true;
    }
    public bool GlobalDisable(Game game,Map? name,bool disabled)
    {
        if(name is not {} key||!game.MapV2Dictionary.TryGetValue(key.ToString(),out var map)||!map.CanBeGloballyDisabled)return false;
        Synchronize(game);map.IsGloballyDisabled=disabled;
        if(disabled){map.IsBanned=false;map.OperationTeam=null;sequence.Remove(key);game.BannedMap=sequence.Count>0?sequence[^1]:null;}
        return true;
    }
    public void Reset(Game game){sequence.Clear();game.ResetMapBp();}
}
