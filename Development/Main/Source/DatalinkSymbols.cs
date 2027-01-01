using NuclearOption.UIStyleSystem;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The confirmed primary comes from the station. Other selected targets
        // live on this client's FCS. Never turn a mouse-over into a selection.
        internal static bool AdditionalMarker(Unit owner,Unit unit)
        {
            if(targets.Count<2||mine==null||mine.Unit!=owner||mine.Input.AutoGun||
               mine.Order==null||mine.Order.Lost)return false;
            for(int i=1;i<targets.Count;i++)
                if(ReferenceEquals(targets[i],unit))return true;
            return false;
        }
    }

    internal static partial class VcsDatalink
    {
        const float BaseMarkSize=30f,MaxMarkSize=BaseMarkSize*1.25f;

        // Native HMD sizes use a 1080-line reference. Keep an incoming missile
        // legible even when the weapon definition requests a very small mark.
        static float MarkSize(in Contact contact,float scale,bool minimal,float fade,
                              float apparent,float focusFactor,bool selected)
        {
            if(minimal)return contact.Friendly?Mathf.Max(4f,3f*scale):Mathf.Max(6f,6f*scale);
            var definition=contact.Unit.definition;
            float relative=definition&&definition.iconSize>0?Mathf.Min(definition.iconSize,1.25f):1f;
            float width=BaseMarkSize*scale*relative;
            if(contact.Missile)
                return selected||contact.Urgent?Mathf.Max(width,Mathf.Max(14f,16f*scale)):
                    Mathf.Max(width*(1f-.22f*fade),Mathf.Max(12f,13f*scale));
            if(contact.Air)
            {
                float falloff=selected?0f:Mathf.Clamp01(apparent*.00004f-.5f)*(1f-focusFactor);
                return Mathf.Max(11f,width*(1f-.55f*falloff));
            }
            return Mathf.Max(10f,width*(1f-.48f*Mathf.SmoothStep(0f,1f,fade/.73f)));
        }

        readonly struct MarkerStyle
        {
            internal readonly float Now;
            readonly GameAssets assets;
            readonly Color friendly,hostile,selected,warning;
            readonly float flash;

            internal MarkerStyle(float now)
            {
                Now=now;
                assets=GameAssets.i;
                var group=ThemeManager.Active;
                var theme=group?group.ColorTheme:null;
                // IMGUI takes the same tint as HUDUnitMarker's UI.Image.
                // The physical HUD's GPU buffer does its own conversion to linear.
                friendly=theme?theme.HudUnitFriendly:(Color)new Color32(123,239,217,255);
                hostile=theme?theme.HudUnitHostile:(Color)new Color32(255,113,88,255);
                selected=theme?theme.HudUnitSelected:(Color)new Color32(255,218,101,255);
                warning=theme?theme.Warning:(Color)new Color32(255,173,68,255);
                flash=.5f+.5f*Mathf.Sin(20f*now);
            }

            internal Color Tint(in Symbol symbol)
            {
                Color color=symbol.Selected?selected:symbol.Friendly?friendly:hostile;
                if(!symbol.Selected&&!symbol.Friendly)
                {
                    float age=Now-symbol.Source.FirstSeen;
                    if(age>=0f&&age<1f)color=Color.Lerp(warning,color,age);
                    if(symbol.Threat)color=Color.Lerp(warning,color,flash);
                    else if(symbol.Closing)color=Color.Lerp(color,warning,.65f);
                }
                color.a*=symbol.Alpha;
                return color;
            }

            internal Sprite SpriteFor(in Symbol symbol)
            {
                var unit=symbol.Source.Unit;
                if(assets)
                {
                    if(symbol.Source.LastKnown&&assets.targetUnitSpriteOld)return assets.targetUnitSpriteOld;
                    if(symbol.Selected)
                    {
                        if(unit.HasRadarEmission()&&unit.radar is Radar radar&&radar&&radar.IsJammed())
                            return assets.targetUnitSpriteJammed;
                        if(!(unit is Building)&&!faction.IsTargetPositionAccurate(unit,20f))
                            return assets.targetUnitSpriteOld;
                        if(symbol.Friendly)return assets.targetUnitSpriteFriendly;
                    }
                    else if(symbol.Minimal)
                        return symbol.Friendly?assets.minimizedFriendlySprite:assets.minimizedHostileSprite;
                }
                // UnitDefinition supplies the game's own class-specific shapes,
                // including custom squad, emplacement and drone definitions.
                var definition=unit.definition;
                if(definition)
                {
                    var icon=symbol.Friendly?definition.friendlyIcon:definition.hostileIcon;
                    if(icon)return icon;
                }
                var squad=symbol.Source.Infantry;
                return squad?ModelAssets.IconFor(squad.SpecIndex):null;
            }
        }
    }
}
