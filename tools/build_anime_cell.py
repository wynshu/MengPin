# -*- coding: utf-8 -*-
"""生成 MengPin 自带的动漫常用词表。

这份清单由 MengPin 项目按常见作品名、角色名人工整理，并逐词标注拼音；
不是从任何商业输入法的细胞词库导出或转换。输出采用 GPL-3.0，与项目一致。
用法：python tools/build_anime_cell.py
"""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "data" / "cells" / "MengPin.Anime.tsv"

# 每行：词语 + 逐字拼音（空格分隔）。普通作品名、角色名用于输入检索。
WORDS = r"""
咒术回战 zhou shu hui zhan
五条悟 wu tiao wu
夏油杰 xia you jie
虎杖悠仁 hu zhang you ren
伏黑惠 fu hei hui
钉崎野蔷薇 ding qi ye qiang wei
干物妹小埋 gan wu mei xiao mai
土间埋 tu jian mai
土间大平 tu jian da ping
海老名菜菜 hai lao ming cai cai
本场切绘 ben chang qie hui
橘希尔芬福特 ju xi er fen fu te
进击的巨人 jin ji de ju ren
艾伦耶格尔 ai lun ye ge er
三笠阿克曼 san li a ke man
阿明阿诺德 a ming a nuo de
利威尔 li wei er
韩吉佐耶 han ji zuo ye
火影忍者 huo ying ren zhe
漩涡鸣人 xuan wo ming ren
宇智波佐助 yu zhi bo zuo zhu
春野樱 chun ye ying
旗木卡卡西 qi mu ka ka xi
宇智波鼬 yu zhi bo you
我爱罗 wo ai luo
海贼王 hai zei wang
路飞 lu fei
罗罗诺亚索隆 luo luo nuo ya suo long
娜美 na mei
乌索普 wu suo pu
山治 shan zhi
托尼托尼乔巴 tuo ni tuo ni qiao ba
妮可罗宾 ni ke luo bin
弗兰奇 fu lan qi
布鲁克 bu lu ke
甚平 shen ping
银魂 yin hun
坂田银时 ban tian yin shi
志村新八 zhi cun xin ba
神乐 shen le
志村妙 zhi cun miao
土方十四郎 tu fang shi si lang
冲田总悟 chong tian zong wu
桂小太郎 gui xiao tai lang
一人之下 yi ren zhi xia
张楚岚 zhang chu lan
冯宝宝 feng bao bao
王也 wang ye
诸葛青 zhu ge qing
张灵玉 zhang ling yu
夏禾 xia he
全职高手 quan zhi gao shou
叶修 ye xiu
苏沐橙 su mu cheng
黄少天 huang shao tian
喻文州 yu wen zhou
周泽楷 zhou ze kai
韩文清 han wen qing
唐柔 tang rou
陈果 chen guo
包荣兴 bao rong xing
阿尔托莉雅 a er tuo li ya
卫宫士郎 wei gong shi lang
远坂凛 yuan ban lin
间桐樱 jian tong ying
吉尔伽美什 ji er jia mei shen
伊莉雅 yi li ya
工作细胞 gong zuo xi bao
红细胞 hong xi bao
白细胞 bai xi bao
血小板 xue xiao ban
巨噬细胞 ju shi xi bao
狐妖小红娘 hu yao xiao hong niang
涂山苏苏 tu shan su su
涂山红红 tu shan hong hong
白月初 bai yue chu
王权富贵 wang quan fu gui
清瞳 qing tong
东方月初 dong fang yue chu
间谍过家家 jian die guo jia jia
劳埃德福杰 lao ai de fu jie
阿尼亚福杰 a ni ya fu jie
约尔福杰 yue er fu jie
葬送的芙莉莲 zang song de fu li lian
芙莉莲 fu li lian
辛美尔 xin mei er
菲伦 fei lun
休塔尔克 xiu ta er ke
孤独摇滚 gu du yao gun
后藤一里 hou teng yi li
伊地知虹夏 yi di zhi hong xia
山田凉 shan tian liang
喜多郁代 xi duo yu dai
药屋少女的呢喃 yao wu shao nv de ne nan
猫猫 mao mao
壬氏 ren shi
鬼灭之刃 gui mie zhi ren
灶门炭治郎 zao men tan zhi lang
灶门祢豆子 zao men mi dou zi
我妻善逸 wo qi shan yi
嘴平伊之助 zui ping yi zhi zhu
富冈义勇 fu gang yi yong
蝴蝶忍 hu die ren
炼狱杏寿郎 lian yu xing shou lang
名侦探柯南 ming zhen tan ke nan
江户川柯南 jiang hu chuan ke nan
工藤新一 gong teng xin yi
毛利兰 mao li lan
灰原哀 hui yuan ai
怪盗基德 guai dao ji de
蜡笔小新 la bi xiao xin
野原新之助 ye yuan xin zhi zhu
野原美伢 ye yuan mei ya
野原广志 ye yuan guang zhi
宝可梦 bao ke meng
皮卡丘 pi ka qiu
千与千寻 qian yu qian xun
龙猫 long mao
天空之城 tian kong zhi cheng
哈尔的移动城堡 ha er de yi dong cheng bao
魔女宅急便 mo nv zhai ji bian
风之谷 feng zhi gu
幽灵公主 you ling gong zhu
你的名字 ni de ming zi
天气之子 tian qi zhi zi
铃芽之旅 ling ya zhi lv
秒速五厘米 miao su wu li mi
罗小黑战记 luo xiao hei zhan ji
罗小黑 luo xiao hei
刺客伍六七 ci ke wu liu qi
伍六七 wu liu qi
梅花十三 mei hua shi san
雾山五行 wu shan wu xing
大理寺日志 da li si ri zhi
灵笼 ling long
时光代理人 shi guang dai li ren
天官赐福 tian guan ci fu
魔道祖师 mo dao zu shi
魏无羡 wei wu xian
蓝忘机 lan wang ji
夏目友人帐 xia mu you ren zhang
夏目贵志 xia mu gui zhi
猫咪老师 mao mi lao shi
紫罗兰永恒花园 zi luo lan yong heng hua yuan
薇尔莉特 wei er li te
未闻花名 wei wen hua ming
本间芽衣子 ben jian ya yi zi
四月是你的谎言 si yue shi ni de huang yan
宫园薰 gong yuan xun
有马公生 you ma gong sheng
来自深渊 lai zi shen yuan
莉可 li ke
雷格 lei ge
娜娜奇 na na qi
排球少年 pai qiu shao nian
日向翔阳 ri xiang xiang yang
影山飞雄 ying shan fei xiong
蓝色监狱 lan se jian yu
洁世一 jie shi yi
蜂乐回 feng le hui
千切豹马 qian qie bao ma
凪诚士郎 zhi cheng shi lang
御影玲王 yu ying ling wang
黑子的篮球 hei zi de lan qiu
黑子哲也 hei zi zhe ye
火神大我 huo shen da wo
越前龙马 yue qian long ma
灌篮高手 guan lan gao shou
樱木花道 ying mu hua dao
流川枫 liu chuan feng
犬夜叉 quan ye cha
杀生丸 sha sheng wan
戈薇 ge wei
东京食尸鬼 dong jing shi shi gui
金木研 jin mu yan
新世纪福音战士 xin shi ji fu yin zhan shi
绫波丽 ling bo li
明日香 ming ri xiang
碇真嗣 ding zhen si
命运石之门 ming yun shi zhi men
冈部伦太郎 gang bu lun tai lang
牧濑红莉栖 mu lai hong li qi
反叛的鲁路修 fan pan de lu lu xiu
鲁路修 lu lu xiu
刀剑神域 dao jian shen yu
桐人 tong ren
亚丝娜 ya si na
从零开始的异世界生活 cong ling kai shi de yi shi jie sheng huo
爱蜜莉雅 ai mi li ya
雷姆 lei mu
拉姆 la mu
为美好的世界献上祝福 wei mei hao de shi jie xian shang zhu fu
阿库娅 a ku ya
惠惠 hui hui
利姆鲁 li mu lu
不死者之王 bu si zhe zhi wang
安兹乌尔恭 an zi wu er gong
链锯人 lian ju ren
电次 dian ci
玛奇玛 ma qi ma
帕瓦 pa wa
我推的孩子 wo tui de hai zi
星野爱 xing ye ai
阿库亚 a ku ya
露比 lu bi
胆大党 dan da dang
绫濑桃 ling lai tao
高仓健 gao cang jian
怪兽八号 guai shou ba hao
日比野卡夫卡 ri bi ye ka fu ka
防风少年 fang feng shao nian
樱遥 ying yao
迷宫饭 mi gong fan
莱欧斯 lai ou si
玛露西尔 ma lu xi er
香格里拉边境 xiang ge li la bian jing
机动战士高达 ji dong zhan shi gao da
阿姆罗 a mu luo
夏亚 xia ya
美少女战士 mei shao nv zhan shi
月野兔 yue ye tu
百变小樱 bai bian xiao ying
木之本樱 mu zhi ben ying
魔法少女小圆 mo fa shao nv xiao yuan
鹿目圆 lu mu yuan
晓美焰 xiao mei yan
凉宫春日的忧郁 liang gong chun ri de you yu
凉宫春日 liang gong chun ri
长门有希 chang men you xi
轻音少女 qing yin shao nv
平泽唯 ping ze wei
秋山澪 qiu shan ling
中二病也要谈恋爱 zhong er bing ye yao tan lian ai
小鸟游六花 xiao niao you liu hua
冰菓 bing guo
折木奉太郎 zhe mu feng tai lang
千反田爱瑠 qian fan tian ai liu
玉子市场 yu zi shi chang
北白川玉子 bei bai chuan yu zi
境界的彼方 jing jie de bi fang
栗山未来 li shan wei lai
强风吹拂 qiang feng chui fu
钻石王牌 zuan shi wang pai
泽村荣纯 ze cun rong chun
飙速宅男 biao su zhai nan
足球小将 zu qiu xiao jiang
大空翼 da kong yi
棋魂 qi hun
进藤光 jin teng guang
藤原佐为 teng yuan zuo wei
死亡笔记 si wang bi ji
夜神月 ye shen yue
琉克 liu ke
全职猎人 quan zhi lie ren
小杰 xiao jie
奇犽 qi ya
酷拉皮卡 ku la pi ka
西索 xi suo
幽游白书 you you bai shu
浦饭幽助 pu fan you zhu
龙珠 long zhu
孙悟空 sun wu kong
贝吉塔 bei ji ta
圣斗士星矢 sheng dou shi xing shi
星矢 xing shi
北斗神拳 bei dou shen quan
城市猎人 cheng shi lie ren
浪客剑心 lang ke jian xin
绯村剑心 fei cun jian xin
钢之炼金术师 gang zhi lian jin shu shi
爱德华艾尔利克 ai de hua ai er li ke
阿尔冯斯 a er feng si
驱魔少年 qu mo shao nian
家庭教师 jia ting jiao shi
沢田纲吉 ze tian gang ji
妖精的尾巴 yao jing de wei ba
纳兹 na zi
露西 lu xi
死神 si shen
黑崎一护 hei qi yi hu
朽木露琪亚 xiu mu lu qi ya
蓝染惣右介 lan ran zong you jie
七大罪 qi da zui
梅利奥达斯 mei li ao da si
黑色五叶草 hei se wu ye cao
阿斯塔 a si ta
石纪元 shi ji yuan
石神千空 shi shen qian kong
约定的梦幻岛 yue ding de meng huan dao
艾玛 ai ma
诺曼 nuo man
盾之勇者成名录 dun zhi yong zhe cheng ming lu
史莱姆 shi lai mu
""".strip()


def main() -> None:
    entries = []
    seen = set()
    for lineno, raw in enumerate(WORDS.splitlines(), 1):
        parts = raw.split()
        if len(parts) < 2:
            raise ValueError(f"第 {lineno} 行缺少拼音：{raw}")
        word, syllables = parts[0], parts[1:]
        pinyin = "".join(syllables)
        initials = "".join(s[0] for s in syllables)
        key = (word, pinyin)
        if key in seen:
            raise ValueError(f"重复词条：{word}")
        seen.add(key)
        entries.append((word, pinyin, initials))

    OUT.parent.mkdir(parents=True, exist_ok=True)
    with OUT.open("w", encoding="utf-8", newline="\n") as f:
        f.write("# name=萌拼动漫词汇（项目整理）\n")
        f.write("# license=GPL-3.0-only\n")
        f.write("# source=tools/build_anime_cell.py；非商业输入法词库导出\n")
        f.write(f"# count={len(entries)}\n")
        for index, (word, pinyin, initials) in enumerate(entries):
            weight = max(12000, 30000 - index * 60)
            f.write(f"{word}\t{pinyin}\t{initials}\t{weight}\n")
    print(f"已生成 {len(entries)} 条：{OUT}")


if __name__ == "__main__":
    main()
