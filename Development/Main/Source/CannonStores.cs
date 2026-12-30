using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        static readonly Vector3 cache=P(.51f,.29f,-.79f);
        static readonly Vector3 raised=P(.408f,1.008f,-.815f);
        static readonly Vector3[] reserve={P(.51f,.126f,-.79f),P(.674f,.126f,-.79f),P(.674f,.266f,-.79f)};
        readonly Transform[] rounds=new Transform[3];
        Vector3 origin;
        Quaternion offered;
        bool picked,fromLoader;
        internal bool Offered=>fromLoader;
        internal Vector3 PickStart=>Root.TransformPoint(origin);
        internal Vector3 PickEnd=>Root.TransformPoint(raised);

        // A low open field case between the right trail and the bearer.
        // Cutouts allow the lower fingers to close under the ready round.
        static void Stores(MeshBuild b)
        {
            var c=P(.587f,0,-.79f);
            b.BevelBox(c+Y*.037f,P(.401f,.048f,.667f),Paint,.009f);
            b.BevelBox(c+Y*.066f,P(.36f,.023f,.636f),Web,.006f);
            for(int s=-1;s<=1;s+=2)
            {
                b.BevelBox(c+P(.19f*s,.106f,0),P(.02f,.178f,.638f),Olive,.007f);
                b.BevelBox(c+P(.188f*s,.196f,0),P(.026f,.017f,.636f),Paint,.003f);
                b.BevelBox(c+P(0,.141f,.321f*s),P(.397f,.24f,.024f),Olive,.006f);
                b.Box(c+P(0,.252f,.318f*s),P(.402f,.018f,.033f),Paint);
                b.BevelBox(c+P(0,.153f,.337f*s),P(.133f,.051f,.009f),Paint,.003f);
                var a=c+P(-.052f,.167f,.346f*s);var d=a+X*.104f;
                Rail(b,.007f,Iron,a,a+P(0,-.048f,.026f*s),d+P(0,-.048f,.026f*s),d);
                foreach(int u in new[]{-1,1})
                {
                    var p=c+P(u*.141f,.132f,.336f*s);
                    b.BevelBox(p,P(.034f,.231f,.012f),Dark,.003f);
                    b.BevelBox(p+Y*.061f+Z*(.01f*s),P(.026f,.058f,.012f),Iron,.004f);
                    b.Cylinder(p+P(-.023f,.091f,.016f*s),p+P(.023f,.091f,.016f*s),.007f,Paint,10);
                    Bolt(b,p+P(0,-.078f,.006f*s),Z*s,.006f);
                    var foot=c+P(u*.125f,.013f,.219f*s);
                    b.Box(foot,P(.073f,.027f,.137f),Dark);
                }
                // Wooden packing spacers between the rows. The centre of the
                // case is open, with accessible space below the gloved hands.
                var separator=c+Z*(s*.216f);
                b.BevelBox(separator+Y*.2f,P(.349f,.021f,.046f),Fawn,.005f);
                for(int u=-1;u<=1;u++)
                    b.BevelBox(separator+P(u*.159f,.16f,0),P(.015f,.212f,.042f),Fawn,.004f);
                for(int u=0;u<2;u++)
                {
                    var pad=separator+P(-.077f+.164f*u,u==0?.221f:.212f,0);
                    b.BevelBox(pad,P(.085f,u==0?.027f:.01f,.045f),Web,.003f);
                }
            }
            Stencil(b,c+P(-.003f,.082f,-.335f),.009f,Buff);
        }

        // Select the real helper only until the player's fingers have closed.
        // Cache in gun space, never world space, to survive origin rebasing.
        void Supply(float phase,bool missile,bool available,bool onHands)
        {
            bool there=VcsCannonCrew.Presentation(owner,out var pos,out var rot,phase);
            if(phase<2||!onHands)picked=false;
            if(!picked)
            {
                fromLoader=there&&phase<4;
                origin=fromLoader?Root.InverseTransformPoint(pos):cache;
                offered=fromLoader?Quaternion.Inverse(Root.rotation)*rot:Quaternion.identity;
                if(onHands&&phase>2.005f)picked=true;
            }
            int total=available?VcsLink.Ammo+VcsLink.Reserve:0;
            var shape=missile?missileMesh:shellMesh;
            if(live.sharedMesh!=shape)
            {
                live.sharedMesh=shape;
                foreach(var t in rounds)t.GetComponent<MeshFilter>().sharedMesh=shape;
            }
            for(int i=0;i<rounds.Length;i++)Visible(rounds[i],total>i+1);
        }
    }
}
