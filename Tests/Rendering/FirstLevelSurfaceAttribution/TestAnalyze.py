import math
import unittest
from Analyze import rotate, local_transform, hit_cube, hit_plane, nearest

class GeometryTests(unittest.TestCase):
    def test_camera_rotation(self):
        q=(0,math.sqrt(.5),0,math.sqrt(.5))
        v=rotate(q,(0,0,1))
        for a,b in zip(v,(1,0,0)): self.assertAlmostEqual(a,b)
    def test_cube_entry_and_clip(self):
        self.assertAlmostEqual(hit_cube((0,0,-2),(0,0,1),.01,10),1.5)
        self.assertIsNone(hit_cube((1,0,-2),(0,0,1),.01,10))
        self.assertIsNone(hit_cube((0,0,0),(0,0,1),.01,10))
        self.assertIsNone(hit_cube((0,0,-2),(0,0,1),1.6,10))
    def test_plane_bounds_and_culling(self):
        self.assertAlmostEqual(hit_plane((0,2,0),(0,-1,0),.01,10),2)
        self.assertIsNone(hit_plane((0,-2,0),(0,1,0),.01,10))
        self.assertIsNone(hit_plane((6,2,0),(0,-1,0),.01,10))
    def test_scaled_rotated_local_space(self):
        obj={"rotation":{"x":0,"y":math.sqrt(.5),"z":0,"w":math.sqrt(.5)},
             "scale":{"x":2,"y":1,"z":4}}
        v=local_transform(obj)((4,0,0))
        for a,b in zip(v,(0,0,1)): self.assertAlmostEqual(a,b)
    def test_nearest_surface_wins(self):
        axes=[(1,0,0),(0,1,0),(0,0,1)]
        scene=[(0,"cube",(0,0,-4),axes),(1,"cube",(0,0,-2),axes)]
        self.assertEqual(nearest(scene,0,0,.01,10),1)

if __name__=="__main__":
    unittest.main()
