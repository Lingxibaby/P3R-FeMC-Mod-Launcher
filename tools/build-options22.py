"""Build the release-specific UI catalogue from the two verified local schema sets."""
from pathlib import Path
import json, re
root=Path(__file__).resolve().parents[1]
r=root/'evidence/v22'
def load(file):
    return json.loads((r/file).read_text(encoding='utf-8-sig'))
zh=load('mainresearch/colors-zh.json')
captions={
'DebugLogLevel':('日志级别','记录达到此级别的日志。详细日志会增加输出量。'),
'AOATrue':('总攻击终结插画','女主角发动总攻击并结束战斗时显示的画面。'),
'AOAText':('总攻击终结台词','与总攻击终结插画一起显示的文字。'),
'BustupTrue':('对话立绘','剧情对话框旁的女主角立绘。'),
'CutinTrue':('暴击与弱点击破特写','攻击弱点或触发暴击时偶尔出现的特写。'),
'GroupEventTrue':('活动合照','特定剧情中的集体照片。'),
'KyotoEventTrue':('京都旅行照片','修学旅行时拍摄的照片。'),
'LevelUpTrue':('升级插画','角色升级时显示的插画。'),
'PartyPanelTrue':('队伍头像','探索迷宫或战斗时右侧面板中的头像。'),
'ShardTrue':('状态菜单插画','角色状态页面中的女主角插画。'),
'CustomBustups':('望月绫时正面立绘','使用 Adrien 绘制的正面立绘。'),
'AnimTrue':('角色动作','自定义动作仍在制作中。'),
'VoiceTrue':('女主角配音','选择游戏内女主角使用的声音。'),
'bluehairandpronounce':('替换英文语音中的称谓','让其他角色使用女性代词指称女主角，仅适用于英语配音。'),
'KotoneRoom':('宿舍房间装饰','使用社区绘制的女主角作品装饰房间。'),
'GregoryHouseRatPoisonDeliverySystem':('豪斯医生主题围裙','Gregory House Apron'),
'OtomeArcade':('街机恋爱游戏','替换可提升魅力的街机游戏中的角色性别设定。'),
'TheodorefromAlvinandTheChipmunks':('天鹅绒房间助手改为西奥多','由西奥多代替伊丽莎白担任女主角的助手。'),
'DeckCompatibilitySwitch':('Steam Deck 兼容模式','测试功能。关闭部分可能在 Linux 上不稳定的界面组件。'),
'TesticlesEventsDorm':('宿舍与剧情替换','测试功能。启用房间替换及目前已修改的剧情。'),
'EnableSunsetTitleScreen':('夕阳标题画面','将标题界面的光照切换为日落风格。')
}
components='邮件图标 日期与时间 菜单界面 普通对话框 内心独白框 互动提示 小地图 人物立绘 城镇地图 队伍面板 时间流逝 获得道具提示 联网功能界面 商店 人格面具状态 对话回顾 按键提示 标题菜单 制作人员名单 战斗特写 过场转场 战斗界面 道具列表 社群界面 引导提示'.split()
keys='MailIcon DateTimePanel CampMenu Textbox MindMessageBox InteractPrompt Minimap Bustup TownMap PartyPanel TimeSkip GetItem NetworkFeatures Shop PersonaStatus Backlog ButtonPrompts TitleMenu StaffRoll Cutin Wipe Battle ItemList Community Guidance'.split()
for key,loc in zip(keys,components):
    captions['Enable'+key]=(loc,'使用 FeMC 的'+loc+'样式。')
groups={'2D Options':'插画与立绘','3D Options':'动作与语音','Voice':'动作与语音','Fun Stuff':'剧情与趣味功能','Theo':'剧情与趣味功能','Misc':'剧情与趣味功能',
'Daytime Music':'音乐 · 白天','School Music (1st semester)':'音乐 · 第一学期','School Music (2nd semester)':'音乐 · 第二学期','Night Music':'音乐 · 夜晚','Event Music':'音乐 · 社群事件',
'Battle Music - Advantage':'音乐 · 先制战斗','Battle Music - Normal':'音乐 · 普通战斗','Tartarus Boss Music':'音乐 · 塔尔塔罗斯首领','Special Boss Music':'音乐 · 特殊首领','UI Components':'界面组件','Debug':'兼容性与调试','Testing':'兼容性与调试'}
def color_group(label):
    h=label.split(' · ')[0]
    for pattern,g in [
        ('^战斗$','战斗'),('战斗|攻击|突袭|特写|回合|战术|防御|弱点','战斗细节'),('^主菜单$','主菜单'),('面具','人格面具'),
        ('社群|人际|人格指数|社交|学校|日历|放学','校园与社群'),('地图|迷宫|地点|移动|场景|探索|野外|交互|互动','地图与探索'),
        ('委托|失踪|请求|任务|失踪者','任务与委托'),('道具|商店|装备|武器|购物','商店与道具'),
        ('对话|消息|独白|邮件|信息|提示|文本|回顾|选择|通话','消息与对话'),
        ('系统|存档|读档|存读档|设置|配置|联网|网络','系统与设置'),('时间|日期|过场|转场|日程','时间与过场'),('菜单|状态|角色','菜单细节')]:
        if re.search(pattern,h):return '配色 · '+g
    return '配色 · 其他'
def main(ver):
    raw=load(f'mainresearch/main-{ver}.json')
    fs=raw['fields']
    for f in fs:
        k=f['key'];g=f['group']
        f['original']=f['label'];f['help']=f.get('description','')
        if f['type']=='color':
            f['label']=zh[k]
            f['group']=color_group(f['label'])
            f['description']=''
        else:
            f['group']=groups[g]
            if 'Music' in g:
                f['description']='可同时勾选多首，游戏会随机选用。' if 'random' in f['help'].lower() else ''
            else:
                f['label'],f['description']=captions[k]
        enumLabels={'DebugLogLevel':['详细','调试','信息','警告','错误'],'AnimTrue':['原版动作','自定义动作（制作中）','趣味动作']}
        if f['type']=='enum':
            for i,c in enumerate(f['choices']):
                c['number']=i
                if k in enumLabels:c['label']=enumLabels[k][i]
                c['label']=c['label'].replace('(Japanese)','（日语）').replace('(Silly)','（趣味版）').replace('(jacket closed)','（外套扣起）')
        f.pop('order',None)
    order=list(dict.fromkeys(groups.values()))+list(dict.fromkeys(f['group'] for f in fs if f['type']=='color'))
    fs.sort(key=lambda f:order.index(f['group']))
    return dict(id='p3rpc.femc',file='Config.json',version=ver,label='FeMC 女主角',description='自定义女主角的插画、动作、配音、剧情、音乐与界面配色。',fields=fs)
mods=load('depresearch/deps-schema.json')
eng={m['id']:m for m in load('depresearch/deps-en.json')}
first=['p3rpc.essentials','P3R.CostumeFramework','p3rpc.skins.universalskeletonfix','BGME.Framework.P3R','BGME.BattleThemes','Ryo.Reloaded','UnrealEssentials','UE.Toolkit.Reloaded','Unreal.UE4SS.Reloaded','Unreal.AtlusScript.Reloaded']
mods.sort(key=lambda m:first.index(m['id']) if m['id'] in first else 20 if len(m['fields'])>1 else 21 if m['fields'] else 22)
for mod in mods:
    en=eng[mod['id']]
    src={f['key']:f for f in en['fields']}
    for f in mod['fields']:
        k=f['key'];f['original']=src[k]['label'];f['help']=src[k]['description']
        f.pop('meta',None)
        if len(mod['fields'])<10:f['group']='全部选项'
        if k=='MaxMemoryUsageDuringAssetLoading':f.update(min=1,max=100)
        if k in ['SecondsToScanBeforeGivingUp','SigScannerNumThreads']:f.update(min=1)
        if k=='GuiConsoleFontScaling':f.update(min=0.01)
    mod['fields'].sort(key=lambda x:x['key']=='LogLevel')
catalog=[main(v) for v in ['2.8.1','2.7.0']]+mods
# Preserve the old pages for rollback. The two existing EventFramework
# settings keep their names, types and enum values in 1.3.1.
for mod_id, previous, current in [('p3rpc.eventframework','1.3.0','1.3.1'),
                                   ('reloaded.sharedlib.hooks','1.16.3','1.16.4')]:
    original=next(m for m in mods if m['id']==mod_id and m['version']==previous)
    catalog.append(dict(original,version=current))
assert len(catalog)==26 and len(set(x['id'] for x in catalog))==23
for mod in catalog:
    fields=mod['fields']
    assert len(fields)==len({f['key'] for f in fields})
    for f in fields:
        if f['type']=='enum':assert f['value'] in [c['key'] for c in f['choices']],f
print([len(c['fields']) for c in catalog],sum(len(c['fields']) for c in mods))
output=root/'v22' if (root/'v22').is_dir() else root
(output/'mod-options.json').write_text(json.dumps(catalog,ensure_ascii=False,separators=(',',':')), encoding='utf-8')
