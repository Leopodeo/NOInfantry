#Requires -Version 7.0
# Optional local developer check. Use the extracted offline field guide.
[CmdletBinding()]
param(
    [string]$Guide=(Join-Path $PSScriptRoot '../../Release/VCS-0.10.0/FieldGuide.html'),
    [string]$OutputDirectory=(Join-Path $PSScriptRoot '../../Build/FieldGuideQA'),
    [ValidateSet(1480,1000,768,390)][int[]]$Widths=@(1480,1000,390),
    [string]$Browser='C:\Program Files\Google\Chrome\Application\chrome.exe'
)

$ErrorActionPreference="Stop"
$file=(Get-Item -LiteralPath $Guide).FullName
if(!(Test-Path -LiteralPath $Browser -PathType Leaf)){throw "Provide -Browser with the path to your installed Chrome."}
$dir=Split-Path -Parent $file
$record=Join-Path $dir 'Verification/0.10.0'
$rows=@(Import-Csv -LiteralPath (Join-Path $record 'Captures.csv'))
if($rows.Count -ne 30 -or @($rows.Image | Sort-Object -Unique).Count -ne 30){throw "Expected 30 distinct captures"}
foreach($row in $rows){
    if($row.Image -notmatch '^[a-zA-Z0-9_-]+$' -or [string]::IsNullOrWhiteSpace($row.Caption) -or
      !(Test-Path -LiteralPath (Join-Path $record "Captures/$($row.Image).png") -PathType Leaf)){
        throw "Missing or invalid guide capture $($row.Image)"
    }
}
$qa=(New-Item -ItemType Directory -Force $OutputDirectory).FullName
$guide=Get-Content -LiteralPath $file -Raw
$probe=@'
<script>
document.querySelectorAll("figure img").forEach(img=>img.loading="eager");
window.addEventListener("load",async()=>{
const markers=[];
let runCheck=document.createElement("output");document.body.appendChild(runCheck);
function test(key,ok){if(!ok)throw Error(key);markers.push(key)}
try{
 test('open',document.querySelectorAll("article:not([hidden])").length===1&&document.getElementById("start").hidden===false);
 const chapters=["start","deploy","fleet","foot","team","squad","medical","drone","guns","plot","pickup","ride","bike","platoon","crew","lens","systems","aim","artillery","limits"];
 test("sections",articles.map(a=>a.id).join()===chapters.join());
 test("nav",links.length===chapters.length&&picker.length===chapters.length);
 test("groups",all("nav .navtitle").length===4&&all("optgroup",picker).length===4);
 test("chapter links",chapters.every((id,i)=>links[i].hash==="#"+id&&picker.options[i].value==="#"+id));
 test("previous and next",all("footer a").length===2*(chapters.length-1));
 test("bench roster",one("#ride").textContent.includes("Ctrl + Tab")&&one("#crew").textContent.includes("Ctrl + Tab"));
 test("ground crew",one("#crew").textContent.includes("E alone keeps you seated")&&one("#crew").textContent.includes("Shift + E"));
 test("door gun",one("#ride").textContent.includes("E or Shift + E"));
 test("single target",one("#lens").textContent.includes("single target")&&one("#aim").textContent.includes("clears the group"));
 test("mission practice",["Field School","Inbound","Motor Pool","Trail Four"].every(s=>one("#start").textContent.includes(s)));
 test("multiplayer limits",one("#limits").textContent.includes("matching VCS and NOInfantry")&&one("#limits").textContent.includes("host validates"));
 test("no duplicate IDs",new Set(all("[id]").map(n=>n.id)).size===all("[id]").length);
 test("offline",location.protocol==="file:"&&!one("script[src],link[href],iframe,video,audio,source")&&
     all("a[href]").every(a=>a.getAttribute("href").startsWith("#")));
 test("no raw markdown",!/\]\([^\)]+\.md/.test(one(".body").textContent));
 test("no developer fixtures",!/private QA fixtures|Tests\/Tactical|\.scenario\.jsonc/i.test(one(".body").textContent));
 const images=all("figure img");
 const newShots={aim:["Incoming"],limits:["Shared"],pickup:["Pickup","Tracking"],medical:["Evac"],bike:["Bike"],foot:["Remote"],guns:["Rifle"],drone:["Rail","Drone"],platoon:["Platoon"],squad:["Wheel"]};
 for(const [chapter,names] of Object.entries(newShots)){
    test("illustrations in "+chapter,names.every(name=>one("#"+chapter+' img[src$="/'+name+'.png"]')));
 }
 test("screenshots",images.length===30&&new Set(images.map(el=>el.src)).size===30);
 for(const img of images){
   test("local capture "+img.src,img.src.startsWith("file:")&&img.src.includes("/Verification/0.10.0/Captures/"));
   test("readable "+img.src,img.complete&&img.naturalWidth>0&&img.naturalWidth===Number(img.getAttribute("width"))&&img.naturalHeight===Number(img.getAttribute("height")));
   test("caption "+img.src,!!img.alt.trim()&&img.alt===img.closest("figure").querySelector("figcaption").textContent);
 }
 const expectedWidth=Number(new URLSearchParams(location.search).get("width"));
 test("viewport "+window.innerWidth,window.innerWidth===expectedWidth);
 test("responsive chapter selector",getComputedStyle(picker).display===(window.innerWidth<=810?"block":"none"));
 test("visible controls",all("tbody td").every(c=>!!c.dataset.label));
 function layout(where){
   if(document.documentElement.scrollWidth>window.innerWidth+1)throw Error("horizontal overflow "+where);
   for(const table of all("article:not([hidden]) .table:not([hidden])"))
     if(table.offsetWidth&&table.scrollWidth>table.clientWidth+2)throw Error("table overflow "+where);
 }
 for(let i=0;i<3;i++){all(".modes button")[i].click();test("mission"+i,!all(".lesson")[i].hidden&&all(".lesson:not([hidden])").length===1)}
 document.querySelectorAll(".lesson")[2].querySelector(".photo").click();
 test("zoom",pop.open&&pop.querySelector("img").src.endsWith("Map.png"));pop.close();
 document.dispatchEvent(new KeyboardEvent("keydown",{key:"/",bubbles:true}));
 test("slash",document.activeElement===box);
 for(const x of ["Ctrl+Tab","Shift+E","AT145","VR96 reload","Trail Four","Inbound","return to your passenger bench","VR96","VR 96","vr-96","UAV","drone camera","MMB","pickup ETA","start bike","bike key","Ctrl+P","Ctrl + G","ctrl+y","Ctrl + F","Ctrl+Shift+T","controller mount","detonate","medical pickup","rescue","death","black screen","holdfire","weapons free","K","U","9","Alt+Y","Alt+Z","Alt+N","No link","vehicle to pickup","carrier ETA","active shells","shell limit","max salvo","full stock","follow me","parking brake","spawn","open ramp","get out","waypoints","turret camera","cabin zoom","multi lock","E","V","Space","LRF","MFD","155mm","MMB","right mouse","Shift + ]","Shift+]","RB+LB","[","\\","thermal","wheel","Follow","mission","fast rope","mortAr","LADS","F9","direct fire","R3","deploy","on foot"]){
   box.value=x;box.dispatchEvent(new Event('input',{bubbles:true}));
   test("find "+x,document.querySelectorAll(".result").length!==0);
 }
 const expected=new Map([["Ctrl+Tab","ride"],["pickup ETA","pickup"],["where is my transport","pickup"],["vehicle tracking","pickup"],
    ["VR96","guns"],["UAV","drone"],["motorbike","bike"],["bike key","bike"],["tank platoon","platoon"],
    ["medical evacuation","medical"],["death","medical"],["hold fire","squad"],["remote charges","foot"]]);
 for(const [q,chapter] of expected){
    box.value=q;search();
    const hit=one(".result a");
    test("first "+q,hit&&document.getElementById(hit.hash.slice(1)).closest("article").id===chapter);
 }
 box.value="Ctrl + P";search();
 const match=one(".result a");const key=match.hash;
 await new Promise(resolve=>{window.addEventListener("hashchange",resolve,{once:true});match.click()});
 test("selected",location.hash===key&&results.hidden&&!back.hidden&&one(".reached")?.id===key.slice(1));
 back.click();
 test("return to search",box.value==="Ctrl + P"&&!results.hidden&&back.hidden&&document.activeElement.hash===key);
 box.value="full stock";search();
 let dest=one(".result a");
 test("full load",dest&&dest.parentElement.textContent.includes("all available rounds"));
 box.focus();box.dispatchEvent(new KeyboardEvent("keydown",{key:"ArrowDown",bubbles:true}));
 test("down",document.activeElement===dest);
 let pickedFirst=false;
 function checkPick(e){pickedFirst=e.target===dest;e.preventDefault()}
 dest.addEventListener("click",checkPick);
 box.focus();box.dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",bubbles:true}));
 test("enter",pickedFirst);
 dest.removeEventListener("click",checkPick);dest.focus();
 dest.dispatchEvent(new KeyboardEvent("keydown",{key:"ArrowUp",bubbles:true}));
 test("up",document.activeElement===box);
 goto(dest.hash);
 test("control row",one(".reached")&&one(".reached").matches("tr")&&one(".reached").textContent.includes("all available rounds"));
 let picked=all(".lesson")[1].querySelector(".reference");
 goto("#"+picked.id);test("mission links",!picked.closest(".lesson").hidden);
 goto("#results");test("non-section fragment",!document.getElementById("start").hidden);
 picker.value="#drone";
 await new Promise(resolve=>{window.addEventListener("hashchange",resolve,{once:true});picker.dispatchEvent(new Event("change"))});
 test("picker",!one("#drone").hidden&&one("nav a.active").hash==="#drone");
 goto("#fleet");
 const list=document.getElementById("fleet");
 test("finder count",!list.hidden&&vehicles.length===44&&vehicles.filter(v=>!v.hidden).length===44);
 function options(id,n){
   const el=one("#vehicle-"+id);
   el.value=n;
   el.dispatchEvent(new Event('input',{bubbles:true}));
   return vehicles.filter(n=>!n.hidden);
 }
 test("airbase 31",options("offer","Airbase").length===31);
 test("direct fire",options("desk","Ground").length>0);
 test("full squad",options("seats","7").length===3);
 test("6 seats",options("seats","6").length===7);
 test("IFV",options("name","ifv").length===3);
 test("IFV missiles",options("name","AT-145").length===2);
 test("spaced weapon",options("name","AT 145").length===2);
 test("compact weapon",options("name","AT145").length===2);
 test("empty set",options("name","radar").length===0&&!one("#vehicle-empty").hidden);
 box.value="Spearhead";search();
 let weaponRows=all(".result a").filter(x=>document.getElementById(x.hash.slice(1)).closest(".fleet"));
 test("finder text",weaponRows.length===1);
 goto(weaponRows[0].hash);
 test("finder direct link",!one(".reached").hidden&&!one(".fleet").hidden&&one(".reached").textContent.includes("Spearhead"));
 test("MAP only",options("offer","Map only").length===13);
 one("#vehicle-reset").click();test("all",vehicles.every(v=>!v.hidden));
 test("air defense",options("desk","Air defense").length>6);
 test("no weapons",options("desk","Driver").length===16);
 test("5th col",all(".fleet td:nth-child(5)").length===44);
 one("#vehicle-reset").click();
 layout("fleet");
 box.value='<img onerror=alert()>';search();
 test("escape",!one(".result")&&results.querySelectorAll("img").length===0);
 for(const a of all("a[href]")){
   test("local fragment "+a.href,!!a.hash&&!!document.getElementById(a.hash.slice(1)));
   if(!a.hash)continue;
   goto(a.hash);
   test("anchor",!document.getElementById(a.hash.slice(1)).closest("article").hidden);
   test("one current chapter "+a.hash,all("nav a[aria-current=page]").length===1&&one("nav a.active").hash===picker.value);
   layout(a.hash);
 }
 goto("#start");showLesson(0);
 test("toc",document.querySelectorAll("nav .active").length===1);
 box.value='Lock';box.dispatchEvent(new Event("input",{bubbles:true}));
 test("result",all(".result").some(n=>n.textContent.includes("Lock, transfer or clear")));
 layout("search");
 document.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape"}));test("reset",box.value===""&&results.hidden);
 const final=window.innerWidth>1200?"#fleet":window.innerWidth>810?"#pickup":"#platoon";
 goto(final);showLesson(0);layout(final);runCheck.textContent="OK "+markers.length+" assertions at "+window.innerWidth+" px";runCheck.hidden=true;
}catch(e){runCheck.textContent="FAILED "+e.message;}
if(parent!==window)parent.postMessage(runCheck.textContent,"*");
},{once:true});
</script>
'@
$infile=Join-Path $qa "FieldGuide-test.html"
$html=$guide.Replace('</body>',"$probe</body>").Replace('src="Verification/','src="'+([Uri]::new($dir+'\Verification\')).AbsoluteUri)
[IO.File]::WriteAllText($infile,$html)
$chrome=$Browser
foreach($width in $Widths){
    if((Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory -lt 1350000){throw "Insufficient headroom for preview"}
    $chapter=if($width -gt 1200){"fleet"}elseif($width -gt 810){"pickup"}else{"platoon"}
    $out=Join-Path $qa "$chapter-$width.png"
    $dom=Join-Path $qa "output-$width.html"
    # Chrome has a minimum top-level window width on Windows. The local
    # child frame keeps the requested CSS viewport even on a narrow phone.
    $wrapper=Join-Path $qa "frame-$width.html"
    $frame=@"
<!doctype html><meta charset="utf-8">
<style>body{margin:0;background:#071216}iframe{display:block;width:${width}px;height:930px;border:0}</style>
<output hidden></output>
<script>
window.addEventListener("message",e=>{
  if(e.source!==document.querySelector("iframe").contentWindow||typeof e.data!=="string")return;
  document.querySelector("output").textContent=e.data;
});
</script>
<iframe title="Local guide check" src="FieldGuide-test.html?width=$width"></iframe>
"@
    [IO.File]::WriteAllText($wrapper,$frame)
    $path=[Uri]::new($wrapper).AbsoluteUri
    $opts=@("--headless=new","--no-first-run","--no-default-browser-check","--hide-scrollbars",
        "--disable-gpu","--disable-background-networking","--disable-extensions","--disable-sync","--disable-component-update",
        "--user-data-dir=`"$qa\Profile`"","--dump-dom","--window-size=$width,930","--screenshot=`"$out`"",
        "--virtual-time-budget=5000","$path")
    $proc=Start-Process -FilePath $chrome -ArgumentList $opts -WindowStyle Hidden -RedirectStandardOutput $dom -RedirectStandardError "$qa/Errors-$width.log" -PassThru -Wait
    if($proc.ExitCode -ne 0){throw "Local guide render failed $($proc.ExitCode)"}
    $html=Get-Content -LiteralPath $dom -Raw
    $v=[regex]::Match($html,"<output[^>]*>([^<]*)</output>").Groups[1].Value
    Write-Output ($v+" "+$out)
    if(!$v.StartsWith("OK ")){throw "Guide assertion failed at $width px. See $dom or $infile"}
}
