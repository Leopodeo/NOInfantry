namespace NOInfantry.Squads
{
    // Dimensionless radius of the AI's uniform tracking-error disk at unit
    // distance. Does not alter armament, damage or projectile collisions.
    internal static class FpvAccuracy
    {
        internal const float Rifle=.026f, LightGun=.046f;
        internal static float Cone(bool infantry,float antiAir,float antiSurface,float antiMissile,string code,string name)
        {
            if(LightCannon(code)||LightCannon(name))return LightGun;
            if(infantry)return Rifle;
            // PIVADS also carries a high anti-surface score. Its .8 air
            // rating still qualifies it for the original gunner accuracy.
            bool dedicated=antiMissile>.1f||antiAir>=.75f||antiAir>.45f&&antiAir>antiSurface;
            return dedicated?0f:LightGun;
        }

        static bool LightCannon(string name)
        {
            if(string.IsNullOrEmpty(name))return false;
            if(name.Contains("12.7")||name.Contains("12,7")||name.Contains(".50"))return true;
            // Keep 125 mm and other larger calibres out of the 25 mm group.
            for(int i=0;i<name.Length-1;i++)
            {
                if(name[i]!='2'||name[i+1]!='3'&&name[i+1]!='5'||i>0&&char.IsDigit(name[i-1]))continue;
                int j=i+2;
                while(j<name.Length&&name[j]==' ')j++;
                if(j+1<name.Length&&(name[j]=='M'||name[j]=='m')&&(name[j+1]=='M'||name[j+1]=='m'))return true;
            }
            return false;
        }
    }
}
