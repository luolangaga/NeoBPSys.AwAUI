from pathlib import Path
import csv
base=Path(__file__).parent
p=base/'ui-migration-matrix.tsv'
with p.open(encoding='utf-8-sig',newline='') as f: rows=list(csv.DictReader(f,delimiter='\t'))
updates={
 'GameStopwatchSettingsPage.xaml':('Plugins/GameStopwatch/GameStopwatchModule.cs; UI/StaticExtensionsPage.cs','静态完整核心迁移','原主题设置、精确秒表、字体颜色和尺寸；原生32/32、业务16/16','真实独立AOT界面；原WPF逐像素尚未验收'),
 'GameStopwatchWindow.xaml':('Plugins/GameStopwatch/GameStopwatchService.cs; GameStopwatchModule.cs','静态完整核心迁移','真实独立透明HWND拖动、隐藏停止视觉刷新、重开保持，r12启动与停用真实验证','真实独立AOT界面；OBS采集尚未验收'),
 'TeamJsonMaker.xaml':('Core/Services/TeamJsonMakerDocument.cs; UI/TeamJsonMakerPage.cs; UI/StaticExtensionsPage.cs','静态完整核心迁移','原JSON结构/队伍成员/ARGB/导入导出；21/21；r12编辑器释放和重新打开验证','真实独立AOT界面；原WPF逐像素尚未验收'),
 'WebRendererManagementPage.xaml':('UI/WebStreamPage.cs; Plugins/WebRenderer/WebBridge.cs; UI/StaticExtensionsPage.cs','原生宿主与原Web运行时已接','真侧车/双WS/热加载/停用关闭；r12 13/13 Web、16/16扩展','独立Web截图和Host路由具证据；管理页像素未通过'),
 'CustomTitleBar.xaml':('UI/MainView.cs; UI/TitleThemeSwitch.cs; UI/ClassicModePages.cs; local FluentTitleBar','原生主窗已接','r12同EXE标题26/26；折叠圆形、悬停展开、主题、置顶、原生系统按钮','主窗真实截图/关键图标通过；未宣称全部窗口像素一致'),
 'ImageCompressionMessageContent.xaml':('UI/MatchDataPages.cs; Core/Services/PortableTeamMediaService.cs','核心对应迁移','实机确认、原图/压缩文件尺寸与安全保存、取消无文件，r11 27/27','部分实机；未逐像素验收'),
 'FrontedDesignerWindow.xaml':('UI/FrontedEditorPage.cs; UI/FrontedDesignerChrome.cs; UI/FrontedAdvancedDesigner.cs; Frontend/FrontedDesignerDocument.cs','核心对应迁移','r12独立真实20/20，WindowOptions8/8，切包25/25，保存热加载13/13；仍缺图高级编辑完全一致','内容差异35.6%→23.5%；未像素完全一致'),
 'AnnouncementOverlay.xaml':('Announcements; UI/MainView.cs; UI/HomePage.cs','已接核心','真实版本说明与安全Markdown、徽标，独立35/35','r11真实截图；原式动画待验收'),
}
for row in rows:
 key=row['OriginalXaml'].split('\\')[-1]
 if key in updates:
  row['NativeSource'],row['CodeCoverage'],row['RemainingOrNotes'],row['PixelAcceptance']=updates[key]
with p.open('w',encoding='utf-8-sig',newline='') as f:
 w=csv.DictWriter(f,fieldnames=rows[0].keys(),delimiter='\t',quoting=csv.QUOTE_ALL);w.writeheader();w.writerows(rows)
print('Updated',sum(r['OriginalXaml'].split('\\')[-1] in updates for r in rows),'UI coverage records')