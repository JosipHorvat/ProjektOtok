using UnityEngine;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

//  OutlineFx © NullTale - https://x.com/NullTale/
namespace OutlineFx
{
    public partial class OutlineFxFeature
    {
        private static readonly int s_Alpha   = Shader.PropertyToID("_Alpha");
        private static readonly int s_MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int s_Step    = Shader.PropertyToID("_Step");
        private static readonly int s_Color   = Shader.PropertyToID("_Color");
        private static readonly int s_Solid   = Shader.PropertyToID("_Solid");
        
        private static readonly int s_AlphaTex    = Shader.PropertyToID("_AlphaTex");
        private static readonly int s_AlphaTO = Shader.PropertyToID("_AlphaTO");
        
        private class Pass : ScriptableRenderPass
        {
            public OutlineFxFeature _owner;
            
            public void Init() => renderPassEvent = _owner._event;

            private sealed class PassData
            {
                public TextureHandle mask, depth, output;
                public Outline[] renderers;
                public Material material;
                public Vector4 step;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                if (!_owner._outlineMat) return;
                var resources = frame.Get<UniversalResourceData>();
                var desc = graph.GetTextureDesc(resources.activeColorTexture);
                desc.name = "Outline mask";
                desc.colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm;
                desc.clearBuffer = false;
                var mask = graph.CreateTexture(desc);
                _owner._outlineMat.SetFloat(s_Alpha, _owner._alphaCutout);
                _owner._outlineMat.SetFloat(s_Solid, _owner._solid);
                
                if (_owner._solidMask._enabled)
                {
                    var sm = _owner._solidMask;
                    _owner._outlineMat.SetTexture(s_AlphaTex, sm._pattern);
                    var xPeriod = 1f / (sm._velocity.x / 1000f);
                    var yPeriod = 1f / (sm._velocity.y / 1000f);
                    var xOffset = sm._velocity.x == 0 ? 0 : (Time.unscaledTime % xPeriod) / xPeriod * sm._scale;
                    var yOffset = sm._velocity.y == 0 ? 0 : (Time.unscaledTime % yPeriod) / yPeriod * sm._scale;
                    
                    var aspectTex = sm._pattern.width / (float)sm._pattern.height;
                    
                    _owner._outlineMat.SetVector(s_AlphaTO, new Vector4(sm._scale * (Screen.width / (float)Screen.height) / aspectTex, sm._scale, xOffset, yOffset));
                }
                

                using var builder = graph.AddUnsafePass<PassData>("Outline FX", out var data);
                data.mask = mask;
                data.material = _owner._outlineMat;
                data.step = _owner._step;
                data.renderers = _renderers.ToArray();
                _renderers.Clear();
                builder.UseTexture(mask, AccessFlags.ReadWrite);
                if (_owner._attachDepth)
                {
                    data.depth = resources.activeDepthTexture;
                    builder.UseTexture(data.depth, AccessFlags.Read);
                }
                if (_owner._output.Enabled)
                {
                    desc.name = _owner._output.Value;
                    desc.clearBuffer = true;
                    desc.clearColor = Color.clear;
                    data.output = graph.CreateTexture(desc);
                    builder.SetGlobalTextureAfterPass(data.output, Shader.PropertyToID(desc.name));
                }
                else data.output = resources.activeColorTexture;
                builder.UseTexture(data.output, AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData d, UnsafeGraphContext ctx) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    RTHandle buffer = d.mask;
                    if (d.depth.IsValid()) cmd.SetRenderTarget(buffer.nameID, ((RTHandle)d.depth).nameID);
                    else cmd.SetRenderTarget(buffer.nameID);
                    cmd.ClearRenderTarget(false, true, Color.clear);
                    foreach (var inst in d.renderers)
                    {
                        if (!inst || !inst._renderer || !inst._renderer.sharedMaterial) continue;
                        cmd.SetGlobalTexture(s_MainTex, inst._renderer.sharedMaterial.mainTexture);
                        cmd.SetGlobalColor(s_Color, inst.Color);
                        cmd.DrawRenderer(inst._renderer, d.material, 0, 0);
                    }
                    cmd.SetGlobalVector(s_Step, d.step);
                    OutlineFxFeature._blit(cmd, buffer, d.output, d.material, 1);
                });
            }
        }
    }
}
