using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        // Small equipment silhouettes in a single atlas. Built once at twice
        // display resolution so the diagonal edges survive fractional UI scales.
        static Texture2D symbols;
        static void BuildSymbols()
        {
            const int wide=80,high=40,count=12;
            var pixels=new Color32[wide*high*count];
            int cell=0;
            void Bar(int x,int y,int width,int height)
            {
                for(int yy=y;yy<y+height;yy++)
                    for(int xx=x;xx<x+width;xx++)
                        if(xx>=0&&xx<wide&&yy>=0&&yy<high)
                            pixels[xx+(high*(cell+1)-yy-1)*wide]=new Color32(255,255,255,255);
            }
            void Slant(int x,int y,int dx,int dy,int weight)
            {
                int n=Mathf.Max(Mathf.Abs(dx),Mathf.Abs(dy));
                for(int i=0;i<=n;i++)Bar(x+i*dx/n,y+i*dy/n,weight,weight);
            }
            for(cell=0;cell<count;cell++)
            {
                if(cell==0||cell==8||cell==9)
                {
                    bool sniper=cell==8,saw=cell==9;
                    Bar(4,16,14,6);Bar(4,16,4,11);Slant(7,24,11,-7,3);
                    Bar(17,14,25,9);Bar(39,14,17,7);Bar(54,16,20,3);Bar(70,15,7,5);
                    Slant(22,22,-3,9,5);Bar(25,26,8,2);
                    if(sniper){Bar(21,7,21,4);Bar(38,5,8,8);Bar(25,11,3,4);Bar(34,11,3,4);Bar(34,22,10,8);}
                    else if(saw){Bar(31,21,15,12);Bar(26,10,6,5);Slant(49,20,7,12,3);}
                    else{Slant(32,21,3,8,6);Bar(23,9,7,5);Bar(51,11,3,5);}
                }
                else if(cell==1)
                {
                    Bar(9,12,57,11);Bar(4,10,7,15);Bar(62,10,7,15);Bar(71,13,5,9);
                    Bar(25,23,17,5);Bar(28,27,5,7);Bar(40,8,11,4);
                }
                else if(cell==2||cell==10)
                {
                    if(cell==10){Slant(30,30,17,-26,5);Bar(21,32,18,4);Slant(39,18,11,15,3);Bar(44,4,9,5);}
                    else {Bar(16,12,30,9);Bar(42,14,29,4);Bar(68,13,6,6);Bar(25,7,9,5);
                        Bar(24,18,14,7);Slant(35,21,-13,13,3);Slant(36,21,13,13,3);}
                }
                else if(cell==3)
                {
                    Bar(24,9,11,13);Bar(45,9,11,13);Bar(33,14,14,5);
                    for(int j=0;j<2;j++){int a=18+26*j;Bar(a+4,18,10,5);Bar(a,21,18,7);Bar(a,30,18,3);}
                }
                else if(cell==4)
                {
                    Bar(15,9,9,7);Bar(25,12,29,11);Bar(56,10,10,15);Slant(40,22,10,12,3);Slant(39,22,-10,12,3);
                }
                else if(cell==5)
                {
                    Slant(26,29,20,-21,6);Bar(44,4,5,9);Bar(46,12,11,4);Slant(28,10,20,20,4);Slant(22,14,10,-10,5);
                }
                else if(cell==6||cell==7)
                {
                    Bar(34,6,12,4);Bar(38,4,14,3);Slant(50,5,6,16,3);Bar(36,10,8,3);
                    if(cell==6){Bar(31,13,18,19);Bar(28,17,24,12);Bar(35,32,10,3);}
                    else {Bar(31,13,18,4);Bar(31,19,18,12);Bar(31,33,18,3);}
                }
                else {Bar(24,11,32,21);Bar(31,7,17,4);Bar(37,5,5,3);}
            }
            symbols=new Texture2D(wide,high*count,TextureFormat.RGBA32,true)
                {name="VCS / equipment",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            symbols.SetPixels32(pixels);symbols.Apply(true,true);
        }
        static void Symbol(Member m,int key,float x,float y,Color color)
        {
            if(!symbols)BuildSymbols();
            int id=key switch
            {
                0 when m.Role==Role.Sniper=>8,
                0 when m.Role==Role.LightMachineGun||m.Role==Role.MachineGun=>9,
                2 when m.Role==Role.Mortar&&!CannonRules.IsGun(m.Weapon)=>10,
                1 when m.Secondary is DemolitionWeapon=>11,
                _=>key
            };
            GUI.color=color;
            GUI.DrawTextureWithTexCoords(new Rect(x,y-10,40,20),symbols,new Rect(0,id/12f,1,1f/12));
        }
    }
}
