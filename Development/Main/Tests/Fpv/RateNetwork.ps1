#Requires -Version 7.0
# No game process required. Frame coalescing, short flicks, 85 ms latency,
# loss, duplicates, reordering, stale leases and invalid body-rate packets.
& "$PSScriptRoot/RateHarness.ps1" -Case Network -Body @'
        static void Assert(bool a,string reason){if(!a)throw new Exception(reason);}
        public static string Run(){
            float worst=0,ackError=0;
            int tests=0;
            foreach(int fps in new[]{20,30,45,59,60,90,120,144,240})
            foreach(int loss in new[]{0,1,2})
            foreach(bool reversed in new[]{false,true}){
                counter=1;
                Time.deltaTime=1f/fps;Time.unscaledTime=0;
                var client=new Squad(false);
                var host=new Squad(true);
                VcsLink.Local=client;
                var send=client.F.Radio;var receive=host.F.Radio;
                var area=Vector3.zero;var delivered=Vector3.zero;var direct=Vector3.zero;var localPilot=new Squad(true);
                int packets=0;
                var queue=new Queue<(float,byte[])>();
                float sim=0;
                string tag=$"{fps}fps lost={loss} reorder={reversed}";
                for(int frame=0;frame<6*fps;++frame){
                    float t=(float)frame/fps;
                    Time.unscaledTime=t;
                    int direction=frame%7<3?1:-1;
                    var rates=new Vector3(frame==fps+1?405f:0,frame==fps*2?-.7f*460f:0,
                        frame<fps*3?direction*151f:0);
                    area+=rates/fps;localPilot.F.Radio.Local(new Controls{Rates=rates,Throttle=1},Time.deltaTime,frame);
                    NetworkManagerNuclearOption.Packet=null;
                    Submit(client,Command.Fly,new Controls{Rates=rates,Throttle=1});
                    var packet=NetworkManagerNuclearOption.Packet;
                    if(packet!=null) {
                        ++packets;
                        Assert(packet.Length==22+28*packet[21],tag+" malformed bytes");
                        if(packets%7>=loss) queue.Enqueue((t+.085f,packet));
                    }
                    while(queue.Count>0&&queue.Peek().Item1<=t){
                        var old=queue.Dequeue().Item2;
                        if(reversed&&queue.Count>0&&queue.Peek().Item1<=t+.018f)
                           HandleRates(host,queue.Dequeue().Item2);
                        HandleRates(host,old);HandleRates(host,old);
                    }
                    while(sim<t){
                        direct+=NextInput(localPilot.F,1f/90,false).Rates/90f;
                        delivered+=NextInput(host.F,1f/90,false).Rates/90f;
                        sim+=1f/90;
                    }
                    client.F.result=delivered;send.Replay(client.F,receive.Played);
                    ackError=Math.Max(ackError,(client.F.result-area).magnitude);
                }
                Assert(packets<=181&&packets>Math.Min(30,fps)*6-3,tag+" sent="+packets);
                worst=Math.Max(worst,(area-delivered).magnitude);
                Assert(ackError<.04f,tag+" unacknowledged input replay drift="+ackError);
                Assert((area-direct).magnitude<.04f,tag+" local travel drift="+(area-direct).magnitude);
                Assert((area-delivered).magnitude<.04f,tag+" coalescing drift="+(area-delivered).magnitude);
                Assert(NextInput(host.F,.01f,false).Rates.sqrMagnitude==0f,tag+" stale rate");
                var before=host.F.Sequence;
                var bad=new Controls{Rates=new Vector3(461,0,0)};
                Assert(!ValidInput(bad),"invalid rates allowed");
                bad.Rates=new Vector3(float.NaN,0,0);Assert(!ValidInput(bad),"NaN rate allowed");
                NetworkManagerNuclearOption.Packet=null;
                for(int j=0;j<20&&NetworkManagerNuclearOption.Packet==null;j++)Submit(client,Command.Fly,new Controls{Rates=Vector3.up});
                var packet2=NetworkManagerNuclearOption.Packet;
                byte[] invalid=(byte[])packet2.Clone();BitConverter.GetBytes(462f).CopyTo(invalid,invalid.Length-16);
                HandleRates(host,invalid);Assert(host.F.Sequence==before,"Invalid slice altered sequence");
                host.F.Lease++;HandleRates(host,packet2);Assert(host.F.Sequence==before,"old lease accepted");
                var selected=new Controls{Track=1234u,TrackNet=56789u};
                Submit(client,Command.Select,selected);
                byte[] pick=NetworkManagerNuclearOption.Packet;
                Assert(pick.Length==29&&pick[20]==(byte)Command.Select&&BitConverter.ToUInt32(pick,21)==1234u&&
                    BitConverter.ToUInt32(pick,25)==56789u,"select failed to preserve both target IDs");
                Submit(client,Command.Select,default);
                pick=NetworkManagerNuclearOption.Packet;
                Assert(pick.Length==29&&BitConverter.ToUInt64(pick,21)==0ul,"release retained a target ID");
                tests++;
            }
            return $"{tests} scenarios passed. Worst travel drift {worst:F5} degrees, replay {ackError:F5} degrees.";
        }
'@
