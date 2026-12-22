# 屏幕贴图层

ScreenSprite 在场景后处理与抗锯齿完成后绘制。主目标和离屏目标都支持。按提交顺序执行直通 alpha 合成，文字和界面交互由调用方负责。

## 托管调用

~~~csharp
var sprites = new[] {
    new ScreenSprite(new Vector4(0, 0, 1, 1), Vector4.One, "UI/menu.png"),
    new ScreenSprite(new Vector4(.05f, .1f, .3f, .08f), new Vector4(0, 0, 0, .7f))
};
renderer.RenderView(level, camera, contentRoot,
    options: new RenderOptions { ScreenSprites = sprites });
~~~

Rect 的四项为目标左上角 x、y、宽、高，均以目标尺寸归一化。允许矩形部分位于目标外，宽高必须大于零。Uv 默认覆盖整张图，四项为左上角 u、v、宽、高，负宽高可翻转。采样使用边缘钳制和线性过滤。Color 为线性 RGBA，alpha 范围为 0 到 1。普通图片按 sRGB 解码，HDR 图片保持线性。Texture 为空时绘制纯色。

该层不受场景曝光、辉光、色调映射、深度和 SSAO 影响。它使用目标的实际宽高，缩放后仍按归一化位置绘制。遮罩、九宫格和输入命中由调用方处理。屏幕文字见 [屏幕文字](ScreenText.md)。调用方也可使用贴图图集和 UV 区域绘制已有字形。

## 原生调用

私有声明位于 Engine/Native/src/renderer_sprites.h。LuoRendererDrawScreenSprite 在 Begin 和 End 之间提交 LuoScreenSprite。该结构体依次包含 rect、uv、color 三个 LuoVec4 和一个 uint32_t texture，大小为 52 字节。texture 为零时绘制纯色，否则必须是已创建的图像句柄。渲染目标不能作为该接口的贴图输入。

Sprite.hlsl 是必需的运行时着色器。根构建会复制整个 Engine/Shaders 目录。公共头和场景契约的接线由集成工作流负责，具体请求见 Workstreams/Rendering-Requests.md。

## 验证

RenderingReadback 覆盖纹理方向、翻转、透明合成、顺序、裁剪范围、后处理与 MSAA、SSAO 同时开启以及非法输入。托管测试覆盖路径加载、纯色贴图、非法矩形和错误后的继续绘制。菜单实际布局和 Unity 画面仍待窗口对照。


## 设计区域缩放

ScreenSprite 的 DesignSize 可选。设置后，Rect 相对于设计区域归一化。渲染时以等比缩放将设计区域居中放入当前目标。ScreenSpriteLayout.FitRect 也可单独用于布局计算。

原菜单 LuoApprovedMenuView.FitStage 使用 1672 × 941 的设计区域。传入该尺寸可保持图像和其他贴图元素的相对位置。设置 FadeOutsideDesign 可将完整设计区域的图像延展至目标边界，并在区域外渐变。该选项要求 Rect 覆盖整个设计区域。

## 四角透明度

CornerOpacity 的四项依次为左上、右上、左下、右下，范围为 0 到 1。透明度沿矩形的两个三角形插值，并与 Color 的 alpha 相乘。FadeOutsideDesign 与手动 CornerOpacity 不能同时设置。

原生渐变调用 LuoRendererDrawScreenSpriteGradient 使用额外的 LuoVec4 指针传入四角透明度。公共契约仍需集成工作流合并。

## 颜色空间

Color 的 RGB 使用线性值。原 Unity 菜单 Graphic 色值在本组 Canvas 对照中按 sRGB 解释。可用 ScreenColor.FromSrgb 转换，第二个参数启用 8 位量化。PNG 纹理由 sRGB 视图解码，alpha 保持线性。实测见 [菜单颜色对照](UnityReference/Colors.md)。

## 采样层级

屏幕贴图固定双线性采样第 0 层。原菜单九张图片的 Unity 导入设置均关闭 mipmap。真实图片缩放对照和 GPU 回归见 [实际菜单图片](UnityReference/Artwork.md)。

## 原菜单扩边复测

[扩边对照](UnityReference/Bleed.md)使用原项目 LuoMenuArtworkBleed 组件。三个视口的 sRGB MAE 为 0.0000147 至 0.0000839，最大通道差为 3。
