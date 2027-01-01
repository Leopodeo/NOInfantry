using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static readonly Color32 fieldRule=new(122,190,195,132),fieldBack=new(5,19,25,197),
            fieldGrey=new(184,216,218,240),fieldDark=new(0,8,11,220);
        static void BeamLine(Vector2 a,Vector2 b,float width,Color tint)
        {
            Vector2 d=b-a;
            float length=d.magnitude;
            if(length<.1f)return;
            var old=GUI.matrix;
            VcsHud.Rotate(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
            Tile(a.x-.32f,a.y-width*.5f,length+.64f,width,tint);
            GUI.matrix=old;
        }
        static Vector2 CompassAxis(float angle)
        {
            float a=angle*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a),-Mathf.Cos(a));
        }
        static void Corners(Vector2 c,float rx,float ry,float length,Color tint,float thick=1.5f)
        {
            for(int i=0;i<4;i++)
            {
                float x=c.x+((i&1)==0?-rx:rx),y=c.y+(i<2?-ry:ry);
                Tile((i&1)==0?x:x-length,y-thick*.5f,length,thick,tint);
                Tile(x-thick*.5f,i<2?y:y-length,thick,length,tint);
            }
        }
        static void FrameText(float x,float y,float width,string label,Color c,int size=14,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=true)
        {
            TypeAt(x+1,y+1,width,label,fieldDark,size,align,bold);
            TypeAt(x,y,width,label,c,size,align,bold);
        }

        static Vector2 FieldPoint(Rect map,Vector3 position)
        {
            return MapPixel(map,position,ChartBearing);
        }
        // Baked 12-pixel plot symbols replace two to four immediate draws per
        // contact. Tint and the thin backing remain legible on bright terrain.
        static readonly Texture2D[] plotIcons=new Texture2D[12];
        static Texture2D PlotIcon(int kind,int colour)
        {
            int id=colour*4+kind;
            if(plotIcons[id])return plotIcons[id];
            const int s=12;
            var pixels=new Color32[s*s];
            Color32 tint=colour==2?deckOrange:colour==1?deckGreen:deckRed;
            for(int y=0;y<s;y++)for(int x=0;x<s;x++)
            {
                float i=Mathf.Abs(x-5.5f),j=Mathf.Abs(y-5.5f);
                float r=Mathf.Max(i,j);
                bool highlight=kind==3?i+j<5.6f&&i+j>=3f:
                    kind==2?Mathf.Min(i,j)<1.5f&&r<5f:kind==1?r<4.2f&&r>1.5f:r<4.2f;
                bool backing=kind==3?i+j<7f:kind==2?Mathf.Min(i,j)<2.6f:true;
                if(backing)pixels[x+y*s]=highlight?tint:fieldDark;
            }
            var tex=new Texture2D(s,s,TextureFormat.RGBA32,false)
                {name="VCS / tactical mark "+id,hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(pixels);tex.Apply(false,true);
            return plotIcons[id]=tex;
        }
        internal static void ClearPlotIcons()
        {
            FreeFaceArt();ReleaseEye();
            for(int i=0;i<plotIcons.Length;i++)
            {
                if(plotIcons[i])UnityEngine.Object.Destroy(plotIcons[i]);
                plotIcons[i]=null;
            }
        }
        internal static bool InsetSelected(Unit owner,Unit unit)=>mine!=null&&mine.Unit==owner&&SelectedTrack(unit);
        static void FieldBlips(Rect map,Unit selected,int first,int end)
        {
            GUI.color=Color.white;
            for(int i=first;i<end;i++)
            foreach(var c in FieldInset.Layers[i])
            {
                int kind=c.Missile?3:c.Air?2:c.Friendly?1:0;
                int colour=c.Selected||c.Urgent?2:c.Friendly?1:0;
                if(!MapSymbols.Draw(c.Unit,c.Friendly,c.LastKnown,c.Pixel,map,c.Missile?11:c.Air?16:11,ChartBearing,
                    colour==2?deckOrange:colour==1?deckGreen:deckRed))
                    FieldInset.Icon(map,c.Pixel,PlotIcon(kind,colour),c.Missile?10:7,c.LastKnown);
                if(c.Selected&&(!selected||c.Id!=selected.persistentID.Id))
                {
                    Corners(c.Pixel,6,6,3,deckOrange);
                    GUI.color=Color.white;
                }
            }
        }
        static void FieldChart(Rect map)
        {
            float x=map.x,y=map.y,w=map.width;
            Tile(x-1,y-1,w+2,w+2,fieldBack);
            float bearing=ChartBearing;
            var projection=new ChartProjection(map,bearing);
            VcsHud.DrawLocalTerrain(map,MapOrigin,span,bearing);
            Tile(x,y,w,w,OpticActive?new Color32(22,27,8,145):new Color32(4,31,40,118));
            var mid=map.center;
            var hull=projection.Pixel(mine.Unit.transform.position);
            for(int i=1;i<=3;i++)
            {
                var grid=new Color32(147,204,205,49);
                Tile(x+w*i/4,y,1,w,grid);Tile(x,y+w*i/4,w,1,grid);
            }
            bool rear=overlayPointer&&ShowRear&&reverseLive&&reverseTexture;
            // The dark title backing must not cover contacts along the north edge.
            Tile(x+1,y+1,w-2,20,OpticActive?darkGlass:new Color32(5,22,30,216));
            Tile(x+1,y+21,w-2,1,dimLine);
            if(rear)
            {
                GUI.color=Color.white;
                GUI.DrawTextureWithTexCoords(new Rect(x,y+w*.176f,w,w*.648f),reverseTexture,new Rect(1,0,-1,1));
            }
            else
            {
                if(mine.Weapons&&!mine.Input.AutoGun&&Envelope>0)
                {
                    float reach=Envelope*w/span;
                    FieldRing(map,hull,reach,fieldRule);
                    float minimum=CurrentMount.Weapon.info.targetRequirements.minRange*w/span;
                    FieldRing(map,hull,minimum,deckOrange);
                }
                var inset=new FieldInset.Projection(map,MapOrigin,span,bearing);
                var hq=mine.Unit.NetworkHQ;
                Unit selected=null;
                if(hq)
                {
                    // This is the general situation inset. The operator's
                    // track filter applies only on the full fire-control page.
                    selected=ConfirmedTrack();
                    FieldInset.Gather(mine.Unit,VcsView.Camera.transform.position,inset,true,selected);
                    FieldBlips(map,selected,0,FieldInset.Weapons);
                    if(mine.Order!=null&&!mine.Order.Lost&&(mine.Order.Contact==0||selected))
                    {
                        Vector2 mark=projection.Pixel(mine.Order.Mark.ToLocalPosition());
                        if(map.Contains(mark))Corners(mark,8,8,5,mine.Signal==VehicleSignal.Ready?deckGreen:deckOrange,1.7f);
                    }
                    else if(selected&&Report(mine,selected,out var fix))
                    {
                        Vector2 mark=projection.Pixel(fix);
                        if(map.Contains(mark))Corners(mark,8,8,5,deckGreen,1.7f);
                    }
                }
                if(HullOnMap(map,hull,true))
                {
                    var dir=CompassAxis(Heading(mine.Unit.transform.forward)-bearing);
                    var side=new Vector2(-dir.y,dir.x);
                    var cursor=CompassAxis(Heading(VcsView.Camera.transform.forward)-bearing);
                    BeamLine(hull,hull+cursor*ChartLength(map,hull,cursor,w*.29f),1.6f,deckGreen);
                    BeamLine(hull-dir*5-side*5,hull+dir*7,4,deckInk);
                    BeamLine(hull-dir*5+side*5,hull+dir*7,4,deckInk);
                    BeamLine(hull-dir*5-side*5,hull+dir*7,2,deckWhite);
                    BeamLine(hull-dir*5+side*5,hull+dir*7,2,deckWhite);
                }
                if(hq)FieldBlips(map,selected,FieldInset.Weapons,FieldInset.Layers.Length);
                FieldInset.Pings(inset);
            }
            if(!rear)DrawDriverMark(map,bearing);
            Corners(mid,w*.5f,w*.5f,12,deckGrey);
            TypeAt(x+7,y+11,w-15,rear?"REAR CAMERA":headUp.Value?"HDG":"N UP",deckWhite,12,TextAnchor.MiddleLeft,true);
            if(!rear)TypeAt(x+5,y+11,w-12,(span/1000).ToString("0")+" KM",OpticActive?lit:deckGreen,12,TextAnchor.MiddleRight,true);
            if(!rear)DrawHome(map,true);
            if(overlayPointer&&!rear&&map.Contains(HudPointer())&&!(mapPinned&&HomeKey(map,true).Contains(HudPointer())))
            {
                var at=HudPointer();
                var d=VcsHud.MapPoint(at-hull,-bearing);
                Tile(at.x,y,1,w,fieldRule);Tile(x,at.y,w,1,fieldRule);
                Tile(x,y+w-22,w,22,fieldBack);
                CenterAt(mid.x,y+w-11,w-6,Bearing(Mathf.Atan2(d.x,-d.y)*Mathf.Rad2Deg)+"   /   "+Distance(d.magnitude*span/w),deckWhite,12);
            }
        }
        static void DriveStrip(Rect map)
        {
            float x=map.xMax+5,y=map.yMax-144;
            Glass(x,y,184,144);
            string camera=ExteriorActive?"EXT":TargetActive?"TGT":OpticActive?"OPTIC":mine.Role==VehicleSeat.Driver?"HATCH":"TURRET";
            TypeAt(x+12,y+16,162,PlatformName(),ice,14,TextAnchor.MiddleLeft,true);
            TypeAt(x+12,y+34,96,Title(mine.Role),aqua,11,TextAnchor.MiddleLeft,true);
            TypeAt(x+108,y+34,64,camera,aqua,11,TextAnchor.MiddleRight,true);
            Tile(x+12,y+46,160,1,dimLine);
            Vector2 mid=new(x+45,y+87);
            float eye=Heading(VcsView.Camera.transform.forward);
            var hull=Heading(mine.Unit.transform.forward);
            var gun=FeedSeat(mine).Selected?.Muzzle;
            // The outside ring and the chassis move independently of the bore.
            FixedAzimuth(mid);
            var old=GUI.matrix;
            VcsHud.Rotate(hull-eye,mid);
            Tile(mid.x-7,mid.y-16,14,32,subtle);
            Tile(mid.x-9,mid.y-10,18,21,deckGrey);
            Tile(mid.x-6,mid.y-13,12,25,new Color32(41,74,84,255));
            Tile(mid.x-6,mid.y-16,12,2,ice);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Tile(mid.x+sign*11-1.6f,mid.y-14,3.2f,29,ice);
                Tile(mid.x+sign*11-1.6f,mid.y+10,3.2f,1,deckInk);
            }
            GUI.matrix=old;
            if(gun)
            {
                VcsHud.Rotate(Heading(gun.forward)-eye,mid);
                Tile(mid.x-2,mid.y-27,4,27,fieldDark);
                Tile(mid.x-1,mid.y-27,2,27,aqua);
                Tile(mid.x-5,mid.y-7,10,14,aqua);
                Tile(mid.x-4,mid.y+2,8,2,deckInk);
                GUI.matrix=old;
            }
            CenterAt(mid.x,y+123,59,Bearing(hull),ice,11);
            float v=Speed(mine);
            TypeAt(x+86,y+70,70,Mathf.Abs(v).ToString("00"),ice,30,TextAnchor.MiddleLeft,true);
            TypeAt(x+130,y+75,41,"KM/H",subtle,11,TextAnchor.MiddleRight,true);
            string gear=v<-.8f?"R":v>.8f?"D":"N";
            Tile(x+87,y+91,15,15,gear=="N"?subtle:aqua);
            CenterAt(x+94.5f,y+98.5f,15,gear,deckInk,11);
            TypeAt(x+107,y+99,70,PowerLabel(compact:true),mine.ParkBrake?deckOrange:aqua,11,TextAnchor.MiddleLeft,true);
            InspectHull();
            var damage=hullPartsLost>0;
            string state=damage?hullPartsLost+" LOST":hullPartCount>0?"INTACT":"--";
            TypeAt(x+87,y+122,86,state,damage?deckOrange:subtle,11,TextAnchor.MiddleLeft,true);
        }
        static void InspectHull()
        {
            if(Time.unscaledTime>=nextCondition)
            {
                nextCondition=Time.unscaledTime+.65f;
                hullPartCount=hullPartsLost=0;
                var parts=mine.Unit.GetAllParts();
                if(parts!=null)foreach(var part in parts)if(part)
                {
                    hullPartCount++;if(part.hitPoints<=0||part.IsDetached())hullPartsLost++;
                }
            }
        }
    }
}

