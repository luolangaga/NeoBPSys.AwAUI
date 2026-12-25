using neo_bpsys_wpf.Core.Services;
using System.Threading.Channels;
var identity="NeoFixture-"+Guid.NewGuid();
var root=Path.Combine(Path.GetTempPath(),identity);Directory.CreateDirectory(root);
var path=Path.Combine(root,"test.bpui");var invalid=Path.Combine(root,"test.exe");File.WriteAllText(path,"fixture");File.WriteAllText(invalid,"fixture");
int passed=0;void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
try{
Check(!await PortableBpuiActivationRelay.TryForwardAsync(identity,path),"no listener returns false");
var channel=Channel.CreateUnbounded<string>();await using(var relay=new PortableBpuiActivationRelay(identity)){
relay.Start(value=>channel.Writer.TryWrite(value));
Check(await PortableBpuiActivationRelay.TryForwardAsync(identity,path),"same user forwards existing BPUI");
Check(await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3))==path,"full path preserved");
Check(!await PortableBpuiActivationRelay.TryForwardAsync(identity,invalid),"non-bpui blocked");
Check(!await PortableBpuiActivationRelay.TryForwardAsync(identity,Path.Combine(root,"missing.bpui")),"missing file blocked");
Check(!await PortableBpuiActivationRelay.TryForwardAsync(identity+"other",path),"different executable identity isolated");
Check(await PortableBpuiActivationRelay.TryForwardAsync(identity,path),"second request accepted");
Check(await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3))==path,"second request delivered");
}
Check(!await PortableBpuiActivationRelay.TryForwardAsync(identity,path),"disposed listener no longer accepts");
Console.WriteLine($"{passed}/9 PASS");
}finally{File.Delete(path);File.Delete(invalid);Directory.Delete(root);}
