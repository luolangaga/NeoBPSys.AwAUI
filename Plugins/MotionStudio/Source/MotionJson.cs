using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.MotionStudio.Models;
namespace neo_bpsys_wpf.MotionStudio.Services;
[JsonSourceGenerationOptions(WriteIndented=true,UseStringEnumConverter=true)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(FrontedBehavior))]
[JsonSerializable(typeof(MotionParameters))]
internal partial class MotionJson : JsonSerializerContext {}
