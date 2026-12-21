$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFile((Join-Path $PSScriptRoot 'NOEditorTools.dll'))
$script:count=0
function Check($name,$actual){if(!$actual){throw "FAIL $name"};$script:count++;Write-Output "PASS $name"}
$m=$a.GetType('NOEditorTools.Transport.MoveUnitMarker').GetMethod('ShowPickup',[Reflection.BindingFlags]'Static,NonPublic')
Check 'Move Unit unboarded outside: show pickup' ($m.Invoke($null,@($false,$false)) -eq $true)
Check 'Move Unit aboard: destination' ($m.Invoke($null,@($true,$false)) -eq $false)
Check 'Move Unit unloaded outside: pickup again' ($m.Invoke($null,@($false,$false)) -eq $true)
Check 'Move Unit at delivery: destination' ($m.Invoke($null,@($false,$true)) -eq $false)
$r=[Activator]::CreateInstance($a.GetType('NOEditorTools.Transport.TransportRules'));$t=[Activator]::CreateInstance($a.GetType('NOEditorTools.Transport.TransportTracker'));$o=[Activator]::CreateInstance($a.GetType('NOEditorTools.Transport.CargoObservation'));$list=[Array]::CreateInstance($o.GetType(),1);$list[0]=$o
$r.SettleSeconds=2;$r.MinimumTravel=5;$o.Identity=7;$o.Alive=$true;$o.InsideDestination=$true;$o.HasRequiredTransport=$true;$o.VerticalError=1;$o.Speed=0;$o.Travel=10;$o.Released=$true
Check 'Delivery not credited immediately' (!$t.Evaluate($r,1,$list,0)); Check 'Delivery credited after settling' ($t.Evaluate($r,1,$list,2)); Check 'Delivered identity recorded' ($t.IsDelivered(7)); Check 'Other identity not marked' (!$t.IsDelivered(8));
$t=[Activator]::CreateInstance($a.GetType('NOEditorTools.Transport.TransportTracker'));$o.InsideDestination=$false;Check 'Outside zone not credited' (!$t.Evaluate($r,1,$list,10));$o.InsideDestination=$true;$o.Travel=0;Check 'Minimum travel required' (!$t.Evaluate($r,1,$list,10));$o.Travel=10;$o.Alive=$false;Check 'Disabled entity not credited' (!$t.Evaluate($r,1,$list,10));$o.Alive=$true;$r.RequireReleased=$true;$o.Released=$false;Check 'Unreleased unit not credited' (!$t.Evaluate($r,1,$list,10));
$policy=$a.GetType('NOEditorTools.RandomTimerPolicy');Check 'Timer rejects reversed range' (!$policy::ValidRange(8,4));Check 'Timer permits valid range' ($policy::ValidRange(4,8));Check 'Timer sampling midpoint' ($policy::Sample(4,8,0.5) -eq 6);Check 'Timer network encoding roundtrip' ($policy::Decode($policy::Encode(6.125)) -eq 6.125)
$metrics=$a.GetType('NOEditorTools.DialogueScrollMetrics');Check 'Dialogue gutter hidden' ($metrics::Gutter(100,15,3,$false) -eq 0);Check 'Dialogue gutter visible' ($metrics::Gutter(100,15,3,$true) -eq 18);Check 'Small dialogue gutter fits' ($metrics::Gutter(10,15,3,$true) -eq 9)
Write-Output "$count checks passed on exact DLL"