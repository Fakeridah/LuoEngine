"""Reference conversion from linear GLTF metallic/roughness data to Luo Lit channels.

Input and output are tightly packed RGBA8 bytes. These are data textures and
must be decoded and uploaded without sRGB conversion.
"""
import math

def _rgba(data):
    if not isinstance(data,(bytes,bytearray,memoryview)): raise TypeError("RGBA bytes required")
    data=bytes(data)
    if len(data)%4: raise ValueError("RGBA byte count must be divisible by four")
    return data

def _factor(value):
    value=float(value)
    if not math.isfinite(value) or not 0<=value<=1: raise ValueError("Factor must be finite and within 0..1")
    return value

def pack_metal_rough(data,metallic,roughness):
    """Source B * metallic -> R, 1 - source G * roughness -> A.

    Set the target material's Smoothness to 1. The renderer reads metal R
    directly and multiplies A by the material Smoothness.
    """
    data=_rgba(data); metallic=_factor(metallic); roughness=_factor(roughness)
    out=bytearray(len(data))
    for i in range(0,len(data),4):
        out[i]=round(data[i+2]*metallic)
        out[i+3]=round(255-data[i+1]*roughness)
    return bytes(out)

def pack_occlusion(data):
    """Copy source R to the G channel read by the Luo Lit shader."""
    data=_rgba(data); out=bytearray([255])*len(data)
    for i in range(0,len(data),4): out[i+1]=data[i]
    return bytes(out)
