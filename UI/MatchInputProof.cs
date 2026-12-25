using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using F=AwA.FluentUI;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    bool matchInputProofStarted;
    // Isolated, offscreen native UI test. No external mouse/keyboard injection.
    void BeginMatchInputProof()
    {
        if (NeoApplication.CaptureTest && InitialPage=="match-input-proof" && Environment.GetEnvironmentVariable("NEOBP_ROLE_COMBO_PROOF") is string roleOutput) { BeginRoleComboProof(roleOutput); return; }
        if(matchInputProofStarted||!NeoApplication.CaptureTest||InitialPage!="match-input-proof"||
           Environment.GetEnvironmentVariable("NEOBP_MATCH_INPUT_FIXTURE_ROOT") is not {} output||
           Root?.Host?.Dispatcher is not {} dispatcher)return;
        matchInputProofStarted=true;Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task Do(Action action)
            {
                var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception e){t.SetException(e);}});
                await t.Task.WaitAsync(TimeSpan.FromSeconds(8));
            }
            void Check(bool ok,string label)
            {
                if(!ok)throw new InvalidOperationException(label);
                File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);
            }
            InputElement GetEditor(string id)
            {
                var host=FindTourElement(Root!.RootElement,e=>e.Id==id)??throw new Exception("Missing actual editor host "+id);
                return FindTourElement(host,e=>e is InputElement) as InputElement??throw new Exception("Missing inner InputElement "+id);
            }
            void ClickInput(InputElement input)
            {
                var root=Root!;var r=input.GetBoundingClientRect();var c=new Point(r.X+r.Width/2,r.Y+r.Height/2);
                var hit=root.Input.HitTester?.HitTest(c);
                Check(ReferenceEquals(hit,input),"actual native editor hit "+input.Id);
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,c,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));
                Check(input.IsFocused,"raw pointer obtains native focus");
            }
            void RawButton(string id)
            {
                var root=Root!;
                var target=FindTourElement(root.RootElement,e=>e.Id==id)??throw new Exception("Missing actual button "+id);
                var r=target.GetBoundingClientRect();var c=new Point(r.X+r.Width/2,r.Y+r.Height/2);
                var hit=root.Input.HitTester?.HitTest(c);bool exact=false;
                for(var e=hit;e is not null;e=e.Parent)if(ReferenceEquals(e,target)){exact=true;break;}
                Check(exact,"actual native button hit "+id);
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,c,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
                root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));
            }
            void Key(PhysicalKey key,KeyModifiers flags=KeyModifiers.None)
            {
                Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,key,flags,false,0,TimeSpan.FromMilliseconds(3)));
                Root.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Up,key,flags,false,0,TimeSpan.FromMilliseconds(4)));
            }
            async Task Type(string id,string[] pieces,Action verify)
            {
                await Do(()=>{ClickInput(GetEditor(id));Key(PhysicalKey.KeyA,KeyModifiers.Control);});
                foreach(string part in pieces){await Do(()=>Root!.Input.DispatchTextInput(part));await Task.Delay(120);}
                await Do(verify);
            }
            try
            {
                await Task.Delay(800);await Do(()=>Go("team"));await Task.Delay(700);
                await Type("HomeTeamNameInput",["A","中","文"],()=>{
                    Check(GetEditor("HomeTeamNameInput").Value=="A中文"&&dataTeamNameDrafts[home]=="A中文","actual TeamName editor retains consecutive Latin/CJK and domain draft");
                    Key(PhysicalKey.Backspace);
                });
                await Task.Delay(150);
                await Do(()=>Check(GetEditor("HomeTeamNameInput").Value=="A中"&&dataTeamNameDrafts[home]=="A中","actual TeamName Backspace retains synchronized value"));
                await Type("HomeTeam-Sur-0",["选","手","1"],()=>Check(GetEditor("HomeTeam-Sur-0").Value=="选手1"&&home.SurMemberList[0].Name=="选手1","actual member name and domain model"));
                await Type("HomeTeamColorInput",["#","FF","11","22","33"],()=>Check(GetEditor("HomeTeamColorInput").Value=="#FF112233"&&dataTeamColorDrafts[home]=="#FF112233","actual hex editor retains all characters"));
                await Do(()=>SaveTourProofImage(Root!,Path.Combine(output,"TeamInput.png")));
                // Actual key submission (not direct setter) and real confirm button commit the draft.
                await Do(()=>Key(PhysicalKey.Enter));await Task.Delay(280);
                await Do(()=>Check(home.ColorHex=="#FF112233","real Enter submission commits normalized team color"));
                await Do(()=>RawButton("HomeTeamNameConfirmButton"));await Task.Delay(280);
                await Do(()=>Check(home.Name=="A中"&&GetEditor("HomeTeamNameInput").Value=="A中","real confirm commits team name and parent redraw preserves it"));
                await Do(()=>RawButton("HomeTeam-Sur-0-More"));await Task.Delay(500);
                await Type("MemberDialogName",["队","员","甲"],()=>Check(GetEditor("MemberDialogName").Value=="队员甲","actual modal name text retains input"));
                await Type("MemberDialogGameId",["A","B","123"],()=>Check(GetEditor("MemberDialogGameId").Value=="AB123","actual modal ID text retains input"));
                await Do(()=>SaveTourProofImage(Root!,Path.Combine(output,"MemberDialogInput.png")));
                await Do(()=>RawButton("MemberDialogSave"));await Task.Delay(500);
                await Do(()=>Check(home.SurMemberList[0].Name=="队员甲"&&home.SurMemberList[0].GameId=="AB123"&&GetEditor("HomeTeam-Sur-0").Value=="队员甲","actual dialog Save commits both fields and updates roster"));
                await Do(()=>RawButton("HomeTeam-Sur-0-More"));await Task.Delay(500);
                await Do(()=>Check(GetEditor("MemberDialogName").Value=="队员甲"&&GetEditor("MemberDialogGameId").Value=="AB123","reopened native modal contains saved values"));
                await Do(()=>RawButton("MemberDialogCancel"));await Task.Delay(450);
                await Do(()=>Go("data"));await Task.Delay(450);
                await Do(()=>Go("team"));await Task.Delay(450);
                await Do(()=>Check(GetEditor("HomeTeamNameInput").Value=="A中"&&GetEditor("HomeTeam-Sur-0").Value=="队员甲","navigate away and reopen retains saved actual data"));
                Member? previous=null;
                await Do(()=>{
                    previous=home.SurMemberList[0];
                    // Real domain's team import replaces each Member object. Synthetic fixture only.
                    var replacement=new Team(Camp.Sur,TeamType.HomeTeam){Name="External team"};
                    replacement.SurMemberList[0].Name="external member";
                    home.ImportTeamInfo(replacement);dataTeamNameDrafts.Remove(home);dataTeamColorDrafts.Remove(home);Refresh();
                });
                await Task.Delay(450);
                await Do(()=>Check(GetEditor("HomeTeamNameInput").Value=="External team"&&GetEditor("HomeTeam-Sur-0").Value=="external member","external team import refreshes retained native editors"));
                await Type("HomeTeam-Sur-0",["新","成员"],()=>Check(home.SurMemberList[0].Name=="新成员"&&previous?.Name=="队员甲","after real domain replacement input callback updates only new member"));
                await Do(()=>SaveTourProofImage(Root!,Path.Combine(output,"AfterImportInput.png")));
                await Do(()=>Go("data"));await Task.Delay(700);
                await Type("Stat-0-破译进度",["1","2","3"],()=>Check(GetEditor("Stat-0-破译进度").Value=="123"&&game.SurPlayerList[0].Data.DecodingProgress=="123","actual game data entry and real PlayerData"));
                await Do(()=>SaveTourProofImage(Root!,Path.Combine(output,"GameDataInput.png")));
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }
            catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
            finally{await Do(()=>HostWindow?.Close());}
        });
    }
}
