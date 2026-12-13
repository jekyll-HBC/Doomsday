"""Encode matched Unity frames, then verify frame counts and timestamps."""
import subprocess
from pathlib import Path

import cv2
import imageio_ffmpeg

root = Path(__file__).resolve().parent
ff = imageio_ffmpeg.get_ffmpeg_exe()
font = "C\\:/Windows/Fonts/msyhbd.ttc"
common = ["-an","-c:v","libx264","-preset","fast","-crf","16","-pix_fmt","yuv420p","-movflags","+faststart"]
def encode(name, args, width):
    path = root / (name+".mp4")
    subprocess.run([ff,"-hide_banner","-loglevel","error","-y",*args,*common,str(path)], check=True)
    reader = cv2.VideoCapture(str(path))
    fps = reader.get(cv2.CAP_PROP_FPS)
    assert fps == 30 and reader.get(cv2.CAP_PROP_FRAME_WIDTH)==width and reader.get(cv2.CAP_PROP_FRAME_HEIGHT)==720
    count = 0
    while reader.grab():
        count += 1
    reader.release()
    assert count == 900
    print(name, width, "x 720", count/fps, "seconds,", path.stat().st_size, "bytes")


def source(name):
    return ["-framerate","30","-i",str(root/name/"%04d.jpg")]


def title(text,x,y,size,color,when="1"):
    return f"drawtext=fontfile='{font}':text='{text}':x={x}:y={y}:fontsize={size}:fontcolor={color}:enable='{when}'"


if __name__=="__main__":
    a,b="D-before","D-after"
    for version in (a,b):
        assert len(list((root/version).glob("????.jpg")))==900
        encode(version,source(version),1280)
    filters=[
        "[0:v]scale=960:540:flags=lanczos[left];[1:v]scale=960:540:flags=lanczos[right];"
        "[left][right]hstack=inputs=2,pad=1920:720:0:86:color=0x101719",
        "drawbox=x=958:y=86:w=4:h=540:color=0x101719:t=fill",
        title("修复前",40,24,36,"0xF4C38A"),title("修复后",1000,24,36,"0x88E6C0"),
        title("D   /   地面修复",1660,29,26,"0xBDCDCF"),
        title("202.30 m    /    30 s    /    同步回放",1450,660,24,"0xBDCDCF"),
        title("01     N 座出生点与连廊    ·    左侧铺装",40,654,30,"white","lt(n,133)"),
        title("02     斑马线    ·    两侧铺装",40,654,30,"white","between(n,133,222)"),
        title("03     校园中心    ·    原有路面",40,654,30,"white","between(n,223,486)"),
        title("04     火箭广场    ·    15 cm 台阶两侧的碰撞斜面",40,654,30,"white","between(n,487,665)"),
        title("05     球场接近段    ·    原有路面",40,654,30,"white","gte(n,666)"),
    ]
    encode("D-comparison",source(a)+source(b)+["-filter_complex",",".join(filters)],1920)
