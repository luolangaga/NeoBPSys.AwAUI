namespace NeoBPSys.AwAUI;
public sealed partial class MainView {
protected override string? GlobalStyleSheet => """
.app{display:flex;flex-direction:column;width:100%;height:100%;min-width:0;min-height:0;overflow:hidden;background-color:#f3f3f3;color:#161616;font-family:'Segoe UI','Microsoft YaHei UI';font-size:14px}
.app-dark{background-color:#202020;color:#f5f5f5}
.titlebar{height:35px;display:flex;flex-direction:row;align-items:center;flex-shrink:0;gap:10px;padding-left:6px}
.caption-button{height:35px;width:46px;display:flex;align-items:center;justify-content:center;transition:background-color 120ms ease}
.caption-button:hover{background-color:#00000012}
.caption-close:hover{background-color:#c42b1c;color:#fff}
.grow{flex-grow:1;min-width:0}
.global{display:flex;flex-direction:row;flex-wrap:wrap;align-items:center;gap:10px;padding:10px 10px 10px;flex-shrink:0}
.summary{width:360px;height:107px;min-height:107px;display:flex;flex-direction:column;justify-content:space-between;gap:3px;padding:10px}
.timer{width:390px;height:107px;min-height:107px;display:flex;flex-direction:column;justify-content:flex-start;gap:7px;padding:10px}
.card{background-color:#ffffffb8;border:1px solid #d8d8d8;border-radius:4px;padding:12px;display:flex;flex-direction:column;gap:10px;min-width:0}
.app-dark .card{background-color:#292929;border:0;border-radius:8px}
.title{font-size:18px;font-weight:600}
.heading{font-size:22px;font-weight:600}
.subtitle{font-size:12px;color:#666}
.app-dark .subtitle{color:#aaa}
.wrap{display:flex;flex-direction:row;flex-wrap:wrap;gap:8px;align-items:flex-start}.character-tile,.character-slot{width:94px;min-height:98px;padding:5px;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:3px;border:1px solid #c9c9c9;border-radius:5px}.character-tile:hover,.character-slot:hover{background-color:#0078d416}.character-slot.selected{border-color:#0078d4;border-width:2px}.character-tile.unavailable{opacity:0.45}.row{display:flex;flex-direction:row;align-items:center;gap:8px;flex-wrap:wrap;min-width:0}
.column{display:flex;flex-direction:column;gap:10px;min-width:0}
.content-shell{display:flex;min-height:0;flex-grow:1;flex-direction:row;overflow:hidden}
.nav{width:200px;flex-shrink:0;display:flex;flex-direction:column;padding:4px 6px;gap:3px;overflow-y:auto;transition:width 200ms cubic-bezier(.2,.8,.2,1)}
.nav-compact{width:48px}
.nav-item{height:38px;flex-shrink:0;display:flex;flex-direction:row;align-items:center;gap:12px;position:relative;padding:5px 10px;border-radius:4px;transition:background-color 120ms ease}
.nav-item:hover{background-color:#0000000b}
.nav-item-active{background-color:#0000000e;font-weight:600}
.nav-marker{position:absolute;left:0;top:10px;width:3px;height:18px;border-radius:2px;background-color:#0078d4}
.app-dark .nav-item:hover{background-color:#ffffff0d}
.app-dark .nav-item-active{background-color:#ffffff13}
.content{flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;overflow-y:auto;padding:12px 18px 18px 6px;gap:10px}
.app .front-content{padding:0;overflow:hidden;gap:0}
.front-tab-host{display:flex;flex-direction:column;flex:1 1 0;min-height:0;padding:0;width:100%;box-sizing:border-box;overflow:hidden}
.front-tab-host .fl-nav-top{flex:none;height:44px;min-height:44px;padding:0 8px;gap:4px;overflow:hidden;border-bottom:1px solid #8882;box-sizing:border-box}
.front-tab-host .fl-nav-top .fl-nav-row{height:40px;min-height:40px;padding:0 16px;gap:8px;border-radius:4px}
.front-tab-host .fl-nav-top .fl-nav-row.fl-active{background:#0000000a}
.app-dark .front-tab-host .fl-nav-top .fl-nav-row.fl-active{background:#2b2b2b}
.front-tab-host .fl-nav-body{flex:1 1 0;height:auto;min-height:0;width:100%;padding:0;border:0;overflow:hidden;display:flex;flex-direction:column}
.front-tab-panel{min-height:0;flex:1 1 0;width:100%;display:block;overflow-y:auto;overflow-x:hidden;box-sizing:border-box}
.front-tab-panel>.column>*{flex-shrink:0}
.front-all{border-radius:8px}
.front-group-title{font-size:16px;font-weight:600}
.front-window-kind{font-size:14px;color:#646464}
.app-dark .front-window-kind{color:#c5c5c5}
.front-win-card>.title{white-space:nowrap;font-size:18px;font-weight:600}
.page-in{animation:page-in 180ms cubic-bezier(.1,.9,.2,1)}
@keyframes page-in{from{opacity:0;transform:translateY(10px)}to{opacity:1;transform:translateY(0px)}}
.btn{min-height:32px;display:flex;flex-direction:row;justify-content:center;align-items:center;gap:6px;padding:5px 11px;border-radius:4px;border:1px solid #d0d0d0;background-color:#fefefe;color:#222;transition:background-color 100ms ease}
.btn:hover{background-color:#e9e9e9}
.btn:active{background-color:#ddd}
.btn-primary{background-color:#0078d4;border-color:#006cbe;color:#fff}
.btn-primary:hover{background-color:#1986d6}
.app-dark .btn{background-color:#353535;border-color:#454545;color:#fff}
.app-dark .btn-primary{background-color:#60cdff;color:#00344e}
.app-dark .btn:hover{background-color:#424242}
.field{min-height:32px;border:1px solid #ccc;border-radius:4px;background-color:#fff;color:#161616}
.field [part=input]{background-color:transparent;color:#161616}
.app-dark .field{background-color:#2b2b2b;border-color:#555;color:#fff}
.app-dark .field [part=input]{color:#fff}
.choice{border:1px solid #d8d8d8;border-radius:4px;background-color:#ffffff;display:flex;align-items:center;gap:8px;padding:6px 10px;min-height:33px}
.app-dark .choice{background-color:#2c2c2c;border-color:#424242}
.selected{border-color:#0078d4;background-color:#e6f2ff}
.app-dark .selected{background-color:#17364c}
.ban-card{width:126px;min-height:126px;display:flex;flex-direction:column;align-items:center;gap:7px;padding:8px;border-radius:5px;border:1px solid #d6d6d6}
.ban-card:hover{background-color:#0078d411}
.ban-disabled{opacity:.5}
.roster-grid{display:flex;flex-direction:row;flex-wrap:wrap;gap:10px;align-items:flex-start}
.avatar{width:84px;height:84px;display:flex;align-items:center;justify-content:center;border-radius:4px;background-color:#67676720;overflow:hidden}
.modal-back{position:absolute;left:0;top:0;right:0;bottom:0;z-index:10;background-color:#00000060;display:flex;align-items:center;justify-content:center}
.modal{width:600px;max-width:90%;max-height:86%;display:flex;flex-direction:column;padding:18px;gap:10px;background-color:#fafafa;border-radius:8px;border:1px solid #999;overflow-y:auto}
.app-dark .modal{background-color:#2b2b2b;border-color:#555}
.hero{height:289px;position:relative;border-radius:0;overflow:hidden;background-color:#202020;flex-shrink:0}.home-content{padding:0;overflow:hidden;background:transparent}.home-layout{position:relative;flex:1;min-height:0;display:flex;flex-direction:column;overflow:hidden;width:100%;height:100%}.app .fwtb-icon{width:25px;height:25px;margin-left:5px;margin-right:14px}.app .fwtb-title{font-size:14px}.app .fl-nav-side .fl-nav-row{height:40px;min-height:40px;padding-left:16px;gap:20px}.app .fl-nav-side{background:transparent}.app-dark .fl-nav-page,.app-dark .fl-nav-body{background:#202020}.app-dark .fl-navigation{background:#202020;border:0}
.hero-info{position:absolute;left:35px;bottom:35px;color:#fff;gap:10px;display:flex;flex-direction:column}
.hero-title{font-size:27px;color:#fff;font-weight:400}
.hero-desc{font-size:15px;color:#fff}.home-notes .af-expand-header{min-height:54px}.home-announcement-count{display:flex;align-items:center;justify-content:center;padding:1px 4px;border-radius:10px;background:#0078d4;color:white;font-size:11px;font-weight:600}
.notice{padding:6px 12px;background-color:#0078d420;border-radius:4px;color:#1264a3}
.app-dark .notice{color:#a2dcff}
.app .fl-nav-body{padding:0;gap:0;border:0;border-radius:0;overflow:hidden;background:transparent}
.app .fl-nav-side .fl-nav-row:first-child{justify-content:flex-start;padding-left:14px}
.app .fl-nav-side .fl-nav-row{height:40px;min-height:40px}
.app .fl-navigation > .fl-split > [part="body"]{border:0;border-radius:0;background:transparent}
.app .fl-nav-side{scrollbar-width:thin;scrollbar-color:#777 transparent}
.app .fl-split [part="pane"]{scrollbar-width:thin;scrollbar-color:#777 transparent}
.app .timer .fw-input-combo.aw-autocomplete-box{min-width:100px;width:100px;max-width:100px}
.app .timer .fw-input-combo.aw-autocomplete-box > [part="container"]{min-width:0;width:100%}
.app .timer .fw-input-combo.aw-combobox{min-width:100px;width:100px}
.app .global .row > text{flex-shrink:0;white-space:nowrap}
.app .global .timer .row{flex-wrap:nowrap;gap:10px}
.app .content{padding:8px 0 16px 0;overflow:auto}
.app .home-content{padding:0;overflow:hidden}
.app .map-content{padding:0 10px 16px 10px}
.app .settings-content{padding:0 10px 16px 10px}
.app .fwtb-lane{flex:1 1 0;max-width:none}
.app .fwtb-spacer{flex:0 0 0;min-width:0;width:0}
.app .fw-input-combo .aw-autocomplete-box-button::before{content:none;display:none}
/* Fluent ComboBox flyouts are portaled outside .app. Match WinUI 3's overlay
   scrollbar in both themes rather than the engine's default white track. */
.aw-combobox-popup,.aw-autocomplete-box-popup{scrollbar-width:thin;scrollbar-color:var(--TextFillColorTertiaryBrush,#777) transparent;}
.aw-autocomplete-box-popup[data-fw-editable-combo]{border-radius:8px;border-color:var(--SurfaceStrokeColorFlyoutBrush,var(--ComboBoxDropDownBorderBrush));padding:4px;gap:2px;}
.aw-autocomplete-box-popup[data-fw-editable-combo]>.aw-autocomplete-box-item{padding:5px 9px;min-height:32px;border-radius:4px;}
.aw-autocomplete-box-popup[data-fw-editable-combo]>.aw-autocomplete-box-item[aria-selected="true"]::before{top:50%;margin-top:-8px;}
.app .fw-input-combo.aw-autocomplete-box .aw-autocomplete-box-button{width:32px;min-width:32px;height:30px;background:transparent;border:0;border-radius:4px;}
.app .fw-input-combo.aw-autocomplete-box .aw-autocomplete-box-button:hover{background-color:var(--SubtleFillColorSecondaryBrush,transparent);}
.app .fw-input-combo.aw-autocomplete-box .aw-autocomplete-box-button:active{background-color:var(--SubtleFillColorTertiaryBrush,transparent);}
.app .fw-input-combo.aw-autocomplete-box:has([part="input"][aria-expanded="true"]) .aw-autocomplete-box-button{background-color:transparent;}
.app .content{scrollbar-width:thin;scrollbar-color:#777 transparent}
.data-stat-card .afu-edit{min-height:35px;}
.data-stat-card .afu-input{height:33px;}
.data-stat-card .afu-edit:not(:focus-within){border-bottom-color:var(--ControlStrokeColorDefaultBrush,var(--aw-border));}
.talent-name .afu-edit{min-height:35px;}
.talent-name .afu-input{height:33px;}
.talent-name .afu-edit:not(:focus-within){border-bottom-color:var(--ControlStrokeColorDefaultBrush,var(--aw-border));}
.backend-nav-view .fl-navigation{flex:1 1 0;width:100%;min-height:0;border:0}
.backend-nav-view .fl-navigation>.fl-split{flex:1 1 0;min-height:0;min-width:0}
.backend-nav-view .fl-navigation>.fl-split>[part="body"]{min-height:0;border:0}
.backend-nav-view .fl-navigation>.fl-split>[part="body"]>[part="pane"]{position:relative;padding:0;border-width:0;border-right:1px solid #8882;overflow:hidden;box-sizing:border-box;transition:width 250ms cubic-bezier(.1,.9,.2,1)}
.app .backend-nav-view .fl-nav-side{position:relative;height:100%;padding:48px 4px 4px;gap:3px;box-sizing:border-box;overflow:hidden}
.app .backend-nav-view .fl-nav-side .fl-nav-row{height:32px;min-height:32px;padding-left:12px;gap:12px;border-radius:4px;justify-content:flex-start;flex-shrink:0}
.app .backend-nav-view .fl-rail .fl-nav-row{padding-left:12px;padding-right:12px;justify-content:flex-start;gap:0}
.backend-nav-view .fl-nav-pill{z-index:1}
.app .backend-pane-toggle{color:var(--TextFillColorPrimaryBrush,#ffffff);transition:background-color 100ms ease,transform 120ms cubic-bezier(.1,.9,.2,1);user-select:none}
.app .backend-pane-toggle .backend-pane-toggle-glyph{color:inherit;pointer-events:none}
.backend-pane-toggle:hover{background-color:#80808026}
.backend-pane-toggle:active{background-color:#8080801f;transform:scale(.9)}
.backend-pane-toggle:focus-visible{outline:2px solid #4cc2ff;outline-offset:-2px}
.backend-pane-toggle-glyph{width:20px;height:20px;flex-shrink:0;pointer-events:none}
.front-tab-host .fl-navigation{flex:1 1 0;width:100%;min-height:0}
.front-tab-host .fl-frame{flex:1 1 0;width:100%;height:100%;min-height:0;min-width:0}
.front-tab-host .fw-page-deck,.front-tab-host .fw-page-layer{flex:1 1 0;min-height:0;min-width:0}
""";
}



