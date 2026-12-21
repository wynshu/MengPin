# -*- coding: utf-8 -*-
"""用开放中文语料校准词频（可选工具）。

用法:
    python tools/calibrate_dict.py --corpus corpus.txt [--dict data/dict.tsv]
                                   [--min-count 20] [--out suggested_supplement.tsv]

做法:
    1. 读入现有 dict.tsv 的词表，按“正向最大匹配”统计语料中每个词的出现次数；
    2. 以“出现次数 × 现有权重/次数的中位数”估算到与 dict.tsv 同一量纲；
    3. 输出明显偏低估的词条（word<TAB>pinyin<TAB>weight），可人工核对后并入
       data/lexicon_supplement.tsv，再运行 tools/build_dict.py。

注意:
    语料需要自行准备，并确认其许可证允许用于词频统计；本脚本不下载任何语料，
    也不改变词表，只给出权重建议。
"""
import argparse
import os
import statistics
import sys
from collections import Counter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_DICT = os.path.join(ROOT, "data", "dict.tsv")


def load_vocab(path):
    vocab = {}
    pinyin_of = {}
    weight_of = {}
    with open(path, "r", encoding="utf-8") as f:
        for raw in f:
            parts = raw.rstrip("\r\n").split("\t")
            if len(parts) < 4:
                continue
            word, pinyin, _initials, weight_s = parts[:4]
            if len(word) < 2 or len(word) > 4 or not pinyin.isascii():
                continue
            try:
                weight = int(weight_s)
            except ValueError:
                continue
            if word not in vocab:
                vocab[word] = pinyin
                weight_of[word] = weight
            elif weight > weight_of[word]:
                weight_of[word] = weight
    return vocab, weight_of


def count_words(text, vocab):
    counts = Counter()
    n = len(text)
    i = 0
    max_len = 4
    while i < n:
        ch = text[i]
        if not ("\u4e00" <= ch <= "\u9fff"):
            i += 1
            continue
        matched = None
        for length in range(min(max_len, n - i), 1, -1):
            cand = text[i:i + length]
            if cand in vocab:
                matched = cand
                break
        if matched:
            counts[matched] += 1
            i += len(matched)
        else:
            i += 1
    return counts


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dict", default=DEFAULT_DICT)
    parser.add_argument("--corpus", required=True)
    parser.add_argument("--min-count", type=int, default=20)
    parser.add_argument("--out", default="")
    args = parser.parse_args()

    if not os.path.exists(args.dict):
        print("找不到词典:", args.dict)
        return 1
    if not os.path.exists(args.corpus):
        print("找不到语料:", args.corpus)
        return 1

    vocab, weight_of = load_vocab(args.dict)
    with open(args.corpus, "r", encoding="utf-8", errors="ignore") as f:
        text = f.read()
    counts = count_words(text, vocab)
    if not counts:
        print("语料中没有命中词表中的词")
        return 1

    ratios = [weight_of[w] / c for w, c in counts.items() if c > 0 and w in weight_of]
    scale = statistics.median(ratios)
    suggestions = []
    for word, count in counts.items():
        if count < args.min_count:
            continue
        old = weight_of.get(word, 0)
        proposed = int(count * scale)
        if proposed > max(1000, int(old * 1.5)):
            suggestions.append((word, vocab[word], proposed, old, count))
    suggestions.sort(key=lambda x: -x[2])

    lines = [
        "# 由 tools/calibrate_dict.py 生成，人工核对后再并入 lexicon_supplement.tsv",
        "# word\tpinyin\tweight\t(旧权重)\t(语料次数)",
    ]
    for word, pinyin, proposed, old, count in suggestions[:300]:
        lines.append(f"{word}\t{pinyin}\t{proposed}\t# {old} -> {count} 次")
    text_out = "\n".join(lines) + "\n"
    if args.out:
        with open(args.out, "w", encoding="utf-8", newline="\n") as f:
            f.write(text_out)
        print(f"候选 {len(suggestions)} 条，已写入 {args.out}")
    else:
        sys.stdout.write(text_out)
    print(f"语料字符数 {len(text)}，命中词条 {len(counts)}，校准系数 {scale:.1f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
