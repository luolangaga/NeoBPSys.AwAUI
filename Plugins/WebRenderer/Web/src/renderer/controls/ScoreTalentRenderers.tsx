import type { RuntimeState, WebRuntimeAsset } from '../../protocol/runtime'
import type { TalentTraitConfig, GlobalScoreConfig } from '../controlTypes'
import { finite } from '../controlTypes'
import { horizontal, vertical } from '../alignment'
import { color } from '../colors'
import { fontFamily, fontWeight } from '../fonts'
import { DynamicImage } from '../image/DynamicImage'
type ScoreCell = { Text?: string; Camp?: string }
type ScoreState = { Cells?: Record<string,ScoreCell> }
type TalentState = { Assets?: WebRuntimeAsset[] }
export function TalentTraitRenderer({ controlId, config, runtime }: { controlId:string; config:TalentTraitConfig; runtime:RuntimeState }) {
  const state=runtime.values[controlId] as TalentState|undefined
  const assets=state?.Assets ?? []
  const size=Math.max(1,finite(config.IconSize,32))
  return <div data-behavior-content data-talent-trait-display style={{width:'100%',height:'100%',display:'flex',flexDirection:'row',alignItems:vertical(config.VerticalAlignment),justifyContent:horizontal(config.HorizontalAlignment),gap:Math.max(0,finite(config.IconGap))}}>
    {assets.map((asset,index)=><DynamicImage key={asset.Token+':'+index} source={asset.Url} generation={runtime.generation} style={{width:size,height:size,objectFit:'contain',flexShrink:0,filter:asset.Grayscale?'grayscale(100%)':undefined}} />)}
  </div>
}
export function GlobalScoreRenderer({controlId,config,runtime,resources}:{controlId:string;config:GlobalScoreConfig;runtime:RuntimeState;resources:Record<string,string>}) {
  const state=runtime.values[controlId] as ScoreState|undefined
  return <div data-behavior-content data-global-score-row style={{position:'relative',width:'100%',height:'100%'}}>
    {(config.Cells??[]).filter(cell=>cell.Visibility!=='Hidden'&&cell.Visibility!=='Collapsed'&&cell.Visibility!==1&&cell.Visibility!==2).map((cell,index)=>{
      const id=cell.Id??String(index), value=state?.Cells?.[id],height=finite(cell.Height,32)
      const camp=value?.Camp,showIcon=(cell.ShowCampIcon??config.ShowCampIcon)===true
      const isBlack=(cell.CampIconColor??config.CampIconColor)==='Black'
      const icon=camp&&showIcon?resources['Resources/'+(camp.toLowerCase()==='hun'?'hunIcon':'surIcon')+(isBlack?'_black':'')+'.png']:undefined
      return <div key={id} data-score-cell={id} style={{position:'absolute',left:finite(cell.X),top:finite(cell.Y),width:finite(cell.Width,75),height,display:'flex',justifyContent:'center',alignItems:'center',gap:3,overflow:'hidden',fontFamily:fontFamily(cell.FontFamily??config.FontFamily),fontWeight:fontWeight(cell.FontWeight??config.FontWeight),fontSize:finite(cell.FontSize,finite(config.FontSize,24)),color:color(cell.Color??config.Color,'#000')}}>
        {icon&&<img src={icon} aria-label={camp+' camp'} style={{width:height*.65,height:height*.65,objectFit:'contain'}}/>}
        <span>{value?.Text??''}</span>
      </div>
    })}
  </div>
}
