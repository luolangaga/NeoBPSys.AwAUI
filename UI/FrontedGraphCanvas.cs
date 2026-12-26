using AwAUI;
using AwAUI.UI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class BehaviorEditor
 {
  // Legacy standalone graph canvas entry now opens the migrated native Fluent node editor window.
  void OpenGraphCanvas()=>OpenNativeAnimationEditorEntry();
 }
}
