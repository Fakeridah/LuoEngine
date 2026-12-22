import copy,json,unittest
from pathlib import Path
import CompareUnityLights as lights

HERE=Path(__file__).resolve().parent

class UnityLightTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.scene=json.loads((HERE/"UnityVisibleLights-2026-12-20.json").read_text(encoding="utf-8-sig"))["scenes"][0]

    def test_linear_color_matches_urp(self):
        light=self.scene["lights"][0]
        level={"lightColor":dict(zip("xyz",(light["colorLinear"][k] for k in "rgb"))),
               "lightIntensity":light["intensity"]}
        self.assertTrue(lights.inspect(self.scene,level,0.000005)["matches"])

    def test_raw_color_and_wrong_intensity_are_rejected(self):
        light=self.scene["lights"][0]
        level={"lightColor":dict(zip("xyz",(light["color"][k] for k in "rgb"))),
               "lightIntensity":light["intensity"]}
        self.assertFalse(lights.inspect(self.scene,level,0.000005)["matches"])
        level["lightColor"]=dict(zip("xyz",(light["colorLinear"][k] for k in "rgb")))
        level["lightIntensity"]*=2
        self.assertFalse(lights.inspect(self.scene,level,0.000005)["intensityMatches"])

    def test_color_temperature_requires_review(self):
        scene=copy.deepcopy(self.scene)
        scene["lights"][0]["useColorTemperature"]=True
        with self.assertRaisesRegex(ValueError,"temperature"):
            lights.inspect(scene,{"lightColor":dict.fromkeys("xyz",1),"lightIntensity":1},0.000005)

if __name__=="__main__":
    unittest.main()
