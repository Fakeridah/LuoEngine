"""Verify screen text through the GPU capture tool."""
import argparse
from pathlib import Path
import subprocess
import tempfile

from VerifyCaptures import read_png


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--app",type=Path,required=True)
    parser.add_argument("--native",type=Path,required=True)
    parser.add_argument("--shaders",type=Path,required=True)
    parser.add_argument("--font",type=Path)
    parser.add_argument("--bold",action="store_true")
    parser.add_argument("--sample",default="LUO 123")
    args=parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="LuoTextTest-") as directory:
        output=Path(directory)/"text.png"
        def command(width,height,size,text,font=None,bold=False):
            cmd=["dotnet",str(args.app.resolve()),"--text",str(args.shaders.resolve()),str(args.native.resolve()),
                 str(output),str(width),str(height),str(size),text]
            if font or bold:
                cmd += [str(font.resolve()) if font else "",str(bold).lower()]
            return cmd
        for width,height,size in ((320,100,36),(480,150,54)):
            subprocess.run(command(width,height,size,args.sample,args.font,args.bold),check=True)
            pixels=read_png(output,width,height)
            points=[]
            levels=set()
            for i in range(0,len(pixels),4):
                r,g,b=pixels[i:i+3]
                if not r==g==b:
                    raise AssertionError("Text should be grayscale on black")
                levels.add(r)
                if r>12:
                    n=i//4
                    points.append((n%width,n//width))
            if len(points)<100 or len(levels)<4:
                raise AssertionError("Missing glyphs or antialiasing")
            x0,x1=min(x for x,y in points),max(x for x,y in points)
            y0,y1=min(y for x,y in points),max(y for x,y in points)
            if abs((x0+x1+1)/2-width/2)>width*.12 or abs((y0+y1+1)/2-height/2)>height*.18:
                raise AssertionError("Text is not centered")
            print(f"{width}x{height} text bounds {x0},{y0}..{x1},{y1}, {len(levels)} gray levels")
        subprocess.run(command(160,80,20,""),check=True)
        if any(read_png(output,160,80)[i] for i in range(0,160*80*4,4)):
            raise AssertionError("Empty text should leave the background unchanged")
        missing=Path(directory)/"missing.ttf"
        failed=subprocess.run(command(160,80,20,"Test",missing),capture_output=True,text=True)
        if failed.returncode==0 or "Font file not found" not in failed.stderr:
            raise AssertionError("Missing font should fail clearly")
    print("Screen text checks passed.")


if __name__=="__main__":
    main()
