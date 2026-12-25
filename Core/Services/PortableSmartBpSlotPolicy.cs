using neo_bpsys_wpf.Core.Models;
namespace neo_bpsys_wpf.Core.Services;
/// <summary>SmartBP recognizes authoritative slot state. Legacy empty slots may be Character placeholders.</summary>
public static class PortableSmartBpSlotPolicy
{
    public static bool IsEmptyRole(Character? role)=>role is null||(string.IsNullOrWhiteSpace(role.Name)&&string.IsNullOrWhiteSpace(role.ImageFileName));
    public static bool CanApplyPending(Character? role,BpSlotCommitState state)=>state==BpSlotCommitState.Pending&&IsEmptyRole(role);
    public static string? CanonicalSlotImage(Character? role)=>string.IsNullOrWhiteSpace(role?.ImageFileName)?null:role.ImageFileName;
    public static int AuthoritativeCount(int listCount,int commitCount)=>Math.Min(listCount,commitCount);
}
