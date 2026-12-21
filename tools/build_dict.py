# -*- coding: utf-8 -*-
"""把 Rime 雾凇拼音基础词库 (base.dict.yaml) 清洗成输入法使用的 dict.tsv。

输出列（制表符分隔）: word \t pinyin \t initials \t weight
  - pinyin 为不带空格的小写字母串，如 "nihao"
  - initials 为声母串，如 "nh"（用于简拼）
  - 只保留纯汉字词条（含扩展区汉字），词长 1~8
用法: python tools/build_dict.py
"""
import os
import re
import sys
from collections import Counter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_FILES = [
    os.path.join(ROOT, "sources", "rime-ice", "base.dict.yaml"),   # 基础词库（词 + 权重）
    os.path.join(ROOT, "sources", "rime-ice", "8105.dict.yaml"),   # 通用规范汉字表（单字 + 字频）
]
OUT_DIR = os.path.join(ROOT, "data")
OUT = os.path.join(OUT_DIR, "dict.tsv")
INTEGRATED_OUT = os.path.join(OUT_DIR, "MengPin.dict.tsv")
ANIME_CELL = os.path.join(OUT_DIR, "cells", "MengPin.Anime.tsv")
SUPPLEMENT = os.path.join(OUT_DIR, "lexicon_supplement.tsv")
# 项目维护的高频词优先级，改善两字母简拼（如 dy→抖音、nh→你好）。
PRIORITY_WORDS = {
    "抖音": ("douyin", "dy", 650000), "你好": ("nihao", "nh", 650000),
    "等等": ("dengdeng", "dd", 650000),
    "我们": ("women", "wm", 600000), "什么": ("shenme", "sm", 600000),
    "谢谢": ("xiexie", "xx", 580000), "微信": ("weixin", "wx", 580000),
    "手机": ("shouji", "sj", 560000), "电脑": ("diannao", "dn", 560000),
    "世界": ("shijie", "sj", 600000),
    "视频": ("shipin", "sp", 560000), "音乐": ("yinyue", "yy", 550000),
    "游戏": ("youxi", "yx", 550000), "朋友": ("pengyou", "py", 530000),
    "现在": ("xianzai", "xz", 560000), "可以": ("keyi", "ky", 560000),
    "微博": ("weibo", "wb", 520000),
}

SYLLABLE_RE = re.compile(r"^[a-z]+$")


def is_cjk(ch: str) -> bool:
    cp = ord(ch)
    return (
        0x4E00 <= cp <= 0x9FFF
        or 0x3400 <= cp <= 0x4DBF
        or 0x20000 <= cp <= 0x2A6DF
        or 0x2A700 <= cp <= 0x2EBEF
        or 0x30000 <= cp <= 0x323AF
        or 0xF900 <= cp <= 0xFAFF
    )


def main() -> int:
    for p in SRC_FILES:
        if not os.path.exists(p):
            print("缺少源词库:", p)
            return 1
    entries = {}
    initials_map = {}
    stats = Counter()
    for src in SRC_FILES:
        with open(src, "r", encoding="utf-8") as f:
            in_body = False
            for raw in f:
                line = raw.rstrip("\r\n")
                if not in_body:
                    if line.strip() == "...":
                        in_body = True
                    continue
                if not line or line.startswith("#"):
                    continue
                parts = line.split("\t")
                if len(parts) < 2:
                    stats["bad_columns"] += 1
                    continue
                word = parts[0].strip()
                syls = parts[1].strip().split()
                weight_s = parts[2].strip() if len(parts) > 2 else "1"
                stats["total"] += 1
                if not word or not syls or not all(SYLLABLE_RE.match(s) for s in syls):
                    stats["bad_pinyin"] += 1
                    continue
                if not all(is_cjk(ch) for ch in word):
                    stats["non_cjk_word"] += 1
                    continue
                if len(word) != len(syls):
                    stats["len_mismatch"] += 1
                    continue
                if len(word) > 8:
                    stats["too_long"] += 1
                    continue
                try:
                    weight = int(float(weight_s))
                except ValueError:
                    weight = 1
                if weight <= 0:
                    weight = 1
                pinyin = "".join(syls)
                initials = "".join(s[0] for s in syls)
                key = (word, pinyin)
                prev = entries.get(key)
                if prev is None or weight > prev:
                    entries[key] = weight
                    initials_map[key] = initials
    for word, (pinyin, initials, weight) in PRIORITY_WORDS.items():
        key = (word, pinyin)
        if key not in entries or weight > entries[key]:
            entries[key] = weight
        initials_map[key] = initials

    # 项目自维护的词频校准补丁：只上调、不删除原始条目
    supplement_applied = 0
    if os.path.exists(SUPPLEMENT):
        with open(SUPPLEMENT, "r", encoding="utf-8") as f:
            for raw in f:
                line = raw.strip()
                if not line or line.startswith("#"):
                    continue
                parts = line.split("\t")
                if len(parts) < 3:
                    continue
                word, pinyin, weight_s = parts[0], parts[1], parts[2]
                if not word or not all(SYLLABLE_RE.match(s) for s in pinyin.split()):
                    continue
                try:
                    weight = max(1, int(float(weight_s)))
                except ValueError:
                    continue
                key = (word, pinyin)
                if key not in entries:
                    # 新词没有现成声母串时，从词库已有读法里找不到就跳过并提示
                    print("  [跳过] 补词条目不存在于基础词表:", word, pinyin)
                    continue
                if weight > entries[key]:
                    entries[key] = weight
                supplement_applied += 1

    os.makedirs(OUT_DIR, exist_ok=True)
    items = sorted(entries.items(), key=lambda kv: (kv[0][1], -kv[1], kv[0][0]))
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        for (word, pinyin), weight in items:
            f.write(f"{word}\t{pinyin}\t{initials_map[(word, pinyin)]}\t{weight}\n")

    # 萌拼整合词典：把项目自整理动漫词表并入同一索引，按“词语+拼音”去重。
    # 基础词库来源与 GPL 许可见 sources/rime-ice 和 licenses；不包含商业输入法细胞词库。
    integrated = dict(entries)
    integrated_initials = dict(initials_map)
    anime_added = 0
    if os.path.exists(ANIME_CELL):
        with open(ANIME_CELL, "r", encoding="utf-8") as f:
            for raw in f:
                line = raw.strip()
                if not line or line.startswith("#"):
                    continue
                parts = line.split("\t")
                if len(parts) < 4:
                    continue
                word, pinyin, initials, weight_s = parts[:4]
                if not word or not pinyin.isascii() or not pinyin.isalpha():
                    continue
                key = (word, pinyin.lower())
                weight = max(1, int(weight_s))
                if key not in integrated or weight > integrated[key]:
                    integrated[key] = weight
                    integrated_initials[key] = initials
                anime_added += 1
    integrated_items = sorted(integrated.items(), key=lambda kv: (kv[0][1], -kv[1], kv[0][0]))
    with open(INTEGRATED_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("# MengPin integrated dictionary; GPL-3.0-only\n")
        f.write("# word\tpinyin\tinitials\tweight\n")
        for (word, pinyin), weight in integrated_items:
            f.write(f"{word}\t{pinyin}\t{integrated_initials[(word, pinyin)]}\t{weight}\n")
    print("词频校准补丁:", supplement_applied, "条")
    print("动漫词表读取:", anime_added, "整合后词条:", len(integrated_items))
    print("整合词典:", INTEGRATED_OUT, f"({os.path.getsize(INTEGRATED_OUT)/1024/1024:.2f} MB)")
    print("原始行数:", stats["total"])
    for k in ("bad_columns", "bad_pinyin", "non_cjk_word", "len_mismatch", "too_long"):
        if stats[k]:
            print(f"  丢弃 {k}: {stats[k]}")
    print("输出词条:", len(items))
    print("文件:", OUT, f"({os.path.getsize(OUT)/1024/1024:.2f} MB)")

    # 简单校验
    sample = {"你好": None, "中国": None, "输入法": None, "石家庄": None}
    for (word, pinyin), weight in items:
        if word in sample and (sample[word] is None or weight > sample[word][1]):
            sample[word] = (pinyin, weight)
    for w, v in sample.items():
        print(f"  校验 {w}: {v}")
    single = sum(1 for (w, _p) in entries if len(w) == 1)
    print("单字词条:", single)
    return 0


if __name__ == "__main__":
    sys.exit(main())