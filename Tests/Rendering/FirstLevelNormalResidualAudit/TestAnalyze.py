import unittest
from Analyze import summarize

class MetricTests(unittest.TestCase):
    def test_metrics_and_direction(self):
        reference=bytes((10,10,10,10,10,10))
        baseline=bytes((30,10,10,10,10,10))
        image=bytes((15,10,10,50,10,10))
        a,b=summarize(image,reference,[0,1],baseline,2)
        self.assertEqual((a["improved"],a["over8"],a["peak"]),(1,0,5))
        self.assertEqual((b["worsened"],b["over32"],b["peak"]),(1,1,40))
        self.assertAlmostEqual(a["meanAbsoluteRgbAverage"],5/3)
    def test_empty_surface(self):
        rows=summarize(b"abc",b"abc",[0],b"abc",2)
        self.assertEqual(rows[1]["pixels"],0)
        self.assertEqual(rows[1]["meanAbsoluteRgbAverage"],0)
    def test_size_check(self):
        with self.assertRaises(ValueError): summarize(b"abc",b"abc",[],b"abc",1)

if __name__=="__main__":
    unittest.main()
