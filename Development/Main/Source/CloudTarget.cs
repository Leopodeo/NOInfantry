using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace NOInfantry.Squads
{
    // At small window sizes the aircraft's other cameras can leave a larger
    // RTHandle pool behind. URP may then give two colour targets made from the
    // same scale descriptor *different* backing sizes (256x133 vs 236x133).
    // Only the native low-resolution cloud pair needs an exact camera size.
    [HarmonyPatch]
    internal static class VcsCloudTarget
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            var pass=typeof(Aircraft).Assembly.GetType("NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature+CloudPass");
            var method=pass==null?null:AccessTools.DeclaredMethod(pass,"RecordRenderGraph",new[]{typeof(RenderGraph),typeof(ContextContainer)});
            if(method!=null&&!method.IsStatic)yield return method;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var code=new List<CodeInstruction>(source);
            var ctor=AccessTools.Constructor(typeof(TextureDesc),new[]{typeof(Vector2),typeof(bool),typeof(bool)});
            // Match both the scale constructor and its named result. Leave a
            // changed game implementation alone, including all unrelated RTs.
            for(int i=0;ctor!=null&&i+2<code.Count;i++)
            {
                if(code[i].opcode!=OpCodes.Call||!Equals(code[i].operand,ctor)||
                   code[i+2].opcode!=OpCodes.Ldstr||code[i+2].operand as string!="_VolumetricCloudTexture")continue;
                code[i].opcode=OpCodes.Ldarg_2;
                code[i].operand=null;
                code.Insert(i+1,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(VcsCloudTarget),nameof(CameraSize))));
                break;
            }
            return code;
        }
        static void CameraSize(ref TextureDesc desc,Vector2 scale,bool dynamicScale,bool xr,ContextContainer frame)
        {
            var data=frame.Get<UniversalCameraData>();
            var target=data.cameraTargetDescriptor;
            if(!dynamicScale&&!xr&&data.camera&&data.camera.cameraType==CameraType.Game&&
               target.width>0&&target.height>0&&target.width<1024&&!target.useDynamicScale&&
               scale.x>0&&scale.y>0&&scale.x<1f&&scale.y<1f)
            {
                desc=new TextureDesc(Mathf.Max(1,Mathf.RoundToInt(target.width*scale.x)),
                    Mathf.Max(1,Mathf.RoundToInt(target.height*scale.y)),false,false);
            }
            else desc=new TextureDesc(scale,dynamicScale,xr);
        }
    }
}
