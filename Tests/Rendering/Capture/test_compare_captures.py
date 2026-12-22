import copy
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
import zlib

import CompareCaptures as cc


def png(path, width, rows, channels, filters):
    def chunk(tag, body):
        return struct.pack(">I",len(body))+tag+body+struct.pack(">I",zlib.crc32(tag+body)&0xffffffff)
    raw = bytearray()
    previous = bytes(width*channels)
    for row, mode in zip(rows, filters):
        raw.append(mode)
        for i, value in enumerate(row):
            a = row[i-channels] if i >= channels else 0
            b = previous[i]
            c = previous[i-channels] if i >= channels else 0
            prediction = (0 if mode == 0 else a if mode == 1 else b if mode == 2
                          else (a+b)//2 if mode == 3 else cc.paeth(a,b,c))
            raw.append((value-prediction)&255)
        previous = row
    path.write_bytes(cc.SIGNATURE+chunk(b"IHDR",struct.pack(">IIBBBBB",width,len(rows),8,
        2 if channels==3 else 6,0,0,0))+chunk(b"IDAT",zlib.compress(raw))+chunk(b"IEND",b""))


def camera():
    return {"position":{"x":1,"y":2,"z":3},"rotation":{"x":0,"y":0,"z":0,"w":1},
            "verticalFov":73.73979,"near":.01,"far":1000}


class CompareTests(unittest.TestCase):
    def test_filters_and_channels(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)/"image.png"
            for channels in (3,4):
                rows=[bytes((i*29+y*37)%256 for i in range(4*channels)) for y in range(5)]
                png(path,4,rows,channels,range(5))
                expected=b"".join(bytes(row[x*channels+c] for x in range(4) for c in range(3))
                                  for row in rows)
                self.assertEqual(cc.read_rgb(path,4,5),expected)
                with self.assertRaises(ValueError):
                    cc.read_rgb(path,5,5)
                data=bytearray(path.read_bytes())
                data[-5] ^= 1
                path.write_bytes(data)
                with self.assertRaises(ValueError):
                    cc.read_rgb(path,4,5)

    def test_camera_provenance(self):
        scene={"scene":"Test_A","sourceSha256":"a"*64,"camera":camera(),"detailCamera":camera()}
        cand={"width":2,"height":2,"scenes":[scene]}
        ref=copy.deepcopy(cand)
        ref.update(renderer="Unity",colorSpace="sRGB",captureMethod="Synthetic test",renderSettings="Synthetic settings")
        ref["scenes"][0]["unitySceneSha256"]="b"*64
        ref["scenes"][0]["camera"]["rotation"]["w"]=-1
        export={"scenes":[{"source":"Assets/Test_A.unity","sha256":"b"*64}]}
        cc.validate(cand,ref,export)
        ref["scenes"][0]["camera"]["verticalFov"]=74
        with self.assertRaises(ValueError):
            cc.validate(cand,ref,export)
        ref["scenes"][0]["camera"]["verticalFov"]=73.73979
        ref["scenes"][0]["unitySceneSha256"]="c"*64
        with self.assertRaises(ValueError):
            cc.validate(cand,ref,export)
        ref["scenes"][0]["unitySceneSha256"]="b"*64
        ref["colorSpace"]="linear"
        with self.assertRaises(ValueError):
            cc.validate(cand,ref,export)

    def test_cli_and_metrics(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp)
            cand,ref,out=root/"candidate",root/"reference",root/"out"
            cand.mkdir(); ref.mkdir()
            scene={"scene":"Test_A","sourceSha256":"a"*64,"camera":camera(),"detailCamera":camera()}
            cm={"width":2,"height":2,"scenes":[scene]}
            rm=copy.deepcopy(cm)
            rm.update(renderer="Unity",colorSpace="sRGB",captureMethod="Synthetic test",renderSettings="Synthetic settings")
            rm["scenes"][0]["unitySceneSha256"]="b"*64
            level=root/"Test_A.json"; level.write_bytes(b"level")
            unity=root/"Assets"/"Test_A.unity"; unity.parent.mkdir(); unity.write_bytes(b"scene")
            digest=lambda data: hashlib.sha256(data).hexdigest()
            cm["scenes"][0]["sourceSha256"]=rm["scenes"][0]["sourceSha256"]=digest(b"level")
            (cand/"capture.json").write_text(json.dumps(cm))
            (ref/"reference.json").write_text(json.dumps(rm))
            export=root/"export.json"
            export.write_text(json.dumps({"scenes":[{"source":"Assets/Test_A.unity","sha256":digest(b"scene")}]}))
            rm["scenes"][0]["unitySceneSha256"]=digest(b"scene")
            (ref/"reference.json").write_text(json.dumps(rm))
            for view in ("spawn","detail"):
                cc.write_rgb(cand/f"Test_A-{view}-no-shadows.png",2,2,bytes(12))
                cc.write_rgb(ref/f"Test_A-{view}.png",2,2,bytes([255,0,0])+bytes(9))
            cmd=[sys.executable,str(Path(cc.__file__)), "--candidate",str(cand),"--reference",str(ref),
                 "--export-report",str(export),"--out",str(out),"--threshold","8",
                 "--levels",str(root),"--unity-root",str(root)]
            result=subprocess.run(cmd,capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stderr)
            report=json.loads((out/"comparison.json").read_text())
            m=report["results"][0]
            self.assertAlmostEqual(m["meanAbsSrgb"],1/12)
            self.assertAlmostEqual(m["meanAbsLinear"],1/12)
            self.assertEqual(m["pixelsOverThreshold"],1)
            self.assertEqual(cc.read_rgb(out/"Test_A-spawn-diff.png",2,2)[:3],bytes([255]*3))
            self.assertEqual(subprocess.run(cmd+["--fail-mae","0"],capture_output=True).returncode,1)
            self.assertEqual(subprocess.run(cmd+["--fail-fraction-over","0.2"],capture_output=True).returncode,1)
            self.assertEqual(subprocess.run(cmd+["--fail-fraction-over","0.25"],capture_output=True).returncode,0)
            self.assertNotEqual(subprocess.run(cmd+["--fail-fraction-over","1.1"],capture_output=True).returncode,0)
            unity.write_bytes(b"changed")
            self.assertNotEqual(subprocess.run(cmd,capture_output=True).returncode,0)


if __name__ == "__main__":
    unittest.main()
