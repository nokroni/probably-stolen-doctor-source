using UnityEngine;
using UnityEngine.Rendering;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class BedsideTypography
    {
        private const int RasterScale = 2;
        private const int RasterMargin = 2;
        private CommandBuffer _rasterCommands;

        // At 16:10 the canvas can have a top inset even at unit or reduced scale.
        // Let IMGUI composite those glyphs with the same clip and origin as the paper.
        private static bool NeedsGlyphRaster(Matrix4x4 canvas) =>
            Mathf.Abs(canvas.m13) > .001f || Mathf.Abs(canvas.m00) > 1.001f || Mathf.Abs(canvas.m11) > 1.001f;

        private void PaintRaster(RenderTexture target,(Mesh Mesh,Material Material)[] sections)
        {
            // The IMGUI clip may start below the entire label target on a letterboxed display.
            // Only the final GUI.DrawTexture should use that screen-space clip and transform.
            _rasterCommands ??= new CommandBuffer();
            try
            {
                _rasterCommands.SetRenderTarget(target);
                _rasterCommands.SetViewport(new Rect(0,0,target.width,target.height));
                _rasterCommands.DisableScissorRect();
                _rasterCommands.ClearRenderTarget(false,true,Color.clear);
                var projection = Matrix4x4.Ortho(0,target.width,target.height,0,-1,1);
                _rasterCommands.SetViewProjectionMatrices(Matrix4x4.identity,projection);
                var model = Matrix4x4.TRS(new Vector3(RasterMargin*RasterScale,RasterMargin*RasterScale,0),
                    Quaternion.identity,new Vector3(RasterScale,-RasterScale,1));
                foreach (var section in sections)
                    _rasterCommands.DrawMesh(section.Mesh,model,section.Material,0,0);
                Graphics.ExecuteCommandBuffer(_rasterCommands);
            }
            finally { _rasterCommands.Clear(); }
        }
    }
}
