"""Generate empty release templates using only the upstream configuration schema."""
import argparse
import configparser
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SAFE = {
    "录制设置": {
        "language(zh_cn/en)": "zh_cn", "是否跳过代理检测(是/否)": "是",
        "是否使用代理ip(是/否)": "否", "保存文件夹是否以作者区分": "是",
        "是否去除名称中的表情符号": "是",
        "视频保存格式ts|mkv|flv|mp4|mp3音频|m4a音频": "ts",
        "原画|超清|高清|标清|流畅": "原画", "同一时间访问网络的线程数": "3",
        "循环时间(秒)": "120", "排队读取网址时间(秒)": "0", "分段录制是否开启": "是",
        "视频分段时间(秒)": "1800", "录制空间剩余阈值(gb)": "1.0",
        "录制完成后自动转为mp4格式": "是", "追加格式后删除原文件": "否",
        "使用代理录制的平台(逗号分隔)": "tiktok, sooplive, twitch, youtu",
    },
    "推送配置": {"直播推送检测频率(秒)": "1800", "开播推送开启(是/否)": "是"},
    "账号密码": {"partner_code": "P-00001", "twitcasting账号类型": "normal"},
}

def write_defaults(out):
    src = configparser.RawConfigParser()
    src.read(ROOT / "config/config.ini", encoding="utf-8-sig")
    for group in src.sections():
        default = {key.lower(): value for key, value in SAFE.get(group, {}).items()}
        for key in src.options(group):
            src.set(group, key, default.get(key, ""))
    out.mkdir(exist_ok=True, parents=True)
    with (out / "config.ini").open("w", encoding="utf-8-sig") as stream:
        src.write(stream)
    (out / "URL_config.ini").write_text("", encoding="utf-8-sig")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("destination", type=Path)
    write_defaults(parser.parse_args().destination)
