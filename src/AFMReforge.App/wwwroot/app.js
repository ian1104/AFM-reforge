const state={page:"overview",offset:0,selectedObservation:null,selectedGroup:null};
const $=id=>document.getElementById(id);
const esc=v=>String(v??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const arr=v=>Array.isArray(v)?v:v==null?[]:[v];
const fmt=v=>v==null||v===""?"—":esc(v);
const number=v=>v==null?"—":Number(v).toLocaleString();
const date=v=>v?new Date(v).toLocaleString():"—";
async function api(url){const r=await fetch(url);if(!r.ok)throw new Error(await r.text());return r.json()}
function setPage(page){
  state.page=page; document.querySelectorAll(".page").forEach(x=>x.classList.remove("active"));
  document.querySelectorAll(".nav button").forEach(x=>x.classList.toggle("active",x.dataset.page===page));
  $("page-"+page).classList.add("active");
  if(document.querySelector('#advancedNav button[data-page="'+page+'"]'))$("advancedNav").open=true; $("title").textContent=({overview:"대시보드",observations:"수집 기록",groups:"시장 분류",analysis:"상세 분석",spreads:"가격 차이 후보",arbitrage:"암시장 차익 탐색",craft:"제작 계산",trades:"도시 간 거래",candidates:"제작 후보",basket:"장바구니",checks:"확인 추천",shared:"외부 시세 (AODP)",settings:"설정",data:"원시 데이터",diagnostics:"진단 정보"})[page]||page;
  if(page==="overview")loadOverview(); if(page==="observations")loadObservations(); if(page==="groups")loadGroups(); if(page==="spreads")loadPriceSpreads(); if(page==="arbitrage")loadArbitrage(); if(page==="craft")openCraft(); if(page==="trades")loadTrades(); if(page==="candidates")loadCandidates(); if(page==="basket")loadBasket(); if(page==="checks")loadChecks(); if(page==="shared")loadShared(); if(page==="settings")loadSettings(); if(page==="data")loadData(0); if(page==="diagnostics")loadDiagnostics();
}
document.querySelectorAll(".nav button").forEach(b=>b.onclick=()=>setPage(b.dataset.page));
// Sortable, paged table. With opts.server the rows are already one sorted page.
const tableStates={};
function tableState(key){return tableStates[key]||(tableStates[key]={sort:null,desc:false,page:0,size:50,filter:""})}
function sortRows(rows,value,desc){
  const missing=v=>v==null||v===""||Number.isNaN(v);
  return rows.map((row,i)=>({row,i,v:value(row)})).sort((a,b)=>{
    if(missing(a.v)||missing(b.v))return missing(a.v)-missing(b.v)||a.i-b.i;
    const d=typeof a.v==="number"&&typeof b.v==="number"?a.v-b.v:String(a.v).localeCompare(String(b.v),"ko",{numeric:true});
    return (desc?-d:d)||a.i-b.i;
  }).map(x=>x.row);
}
function pagedTable(host,key,columns,rows,opts={}){
  const st=tableState(key),server=opts.server;
  if(!server&&st.filter!==(opts.filter||"")){st.filter=opts.filter||"";st.page=0}
  const total=server?server.total:rows.length;
  const pages=Math.max(1,Math.ceil(total/st.size));
  st.page=Math.min(st.page,pages-1);
  let view=rows;
  if(!server){const col=columns.find(x=>x.id===st.sort);if(col)view=sortRows(rows,col.value,st.desc);view=view.slice(st.page*st.size,(st.page+1)*st.size)}
  const head=columns.map(x=>'<th class="sortable" data-col="'+x.id+'" title="눌러서 정렬">'+x.title+(st.sort===x.id?(st.desc?" ▼":" ▲"):"")+'</th>').join("");
  const body=view.map((r,i)=>'<tr'+(opts.onRow?' class="clickable" data-row="'+i+'"':'')+'>'+columns.map(x=>'<td>'+x.html(r)+'</td>').join("")+'</tr>').join("");
  const nav=(label,page,off)=>'<button class="action" data-go="'+page+'"'+(off?" disabled":"")+'>'+label+'</button>';
  host.innerHTML='<div class="panel table-wrap"><table><thead><tr>'+head+'</tr></thead><tbody>'+body+'</tbody></table></div>'+
    '<div class="pagination"><span class="muted">전체 '+number(total)+'건 중 '+number(total?st.page*st.size+1:0)+'–'+number(Math.min(total,(st.page+1)*st.size))+'</span>'+
    '<select class="page-size">'+[25,50,100].map(n=>'<option value="'+n+'"'+(n===st.size?" selected":"")+'>'+n+'개씩</option>').join("")+'</select>'+
    nav("« 처음",0,st.page===0)+nav("‹ 이전",st.page-1,st.page===0)+'<span>'+number(st.page+1)+' / '+number(pages)+'</span>'+nav("다음 ›",st.page+1,st.page>=pages-1)+nav("끝 »",pages-1,st.page>=pages-1)+'</div>';
  const redraw=()=>server?server.reload():pagedTable(host,key,columns,rows,opts);
  host.querySelectorAll("th[data-col]").forEach(th=>th.onclick=()=>{
    const col=columns.find(x=>x.id===th.dataset.col);
    if(st.sort===col.id)st.desc=!st.desc;else{st.sort=col.id;st.desc=!!col.number}
    st.page=0;redraw();
  });
  host.querySelectorAll("[data-go]").forEach(b=>b.onclick=()=>{st.page=Number(b.dataset.go);redraw()});
  host.querySelector(".page-size").onchange=e=>{st.size=Number(e.target.value);st.page=0;redraw()};
  if(opts.onRow)host.querySelectorAll("tr[data-row]").forEach(tr=>tr.onclick=()=>opts.onRow(view[Number(tr.dataset.row)]));
}
// Column helpers: numbers and dates sort by value, not by their text.
const col=(id,title,value,html)=>({id,title,value,html:html||(r=>fmt(value(r)))});
const numCol=(id,title,value,html)=>({id,title,number:true,value:r=>{const v=value(r);return v==null||v===""?null:Number(v)},html:html||(r=>number(value(r)))});
const dateCol=(id,title,value)=>({id,title,number:true,value:r=>Date.parse(value(r))||null,html:r=>date(value(r))});
// One-sided prices: what to look up in game next.
let checkRows=[],checkRequest=0;
// The name without the tier word finds every tier and enchant in one game search.
function searchWord(id){
  const baseId=String(id).split("@")[0],name=koNames[baseId];
  return name&&/^T[4-8]_/.test(baseId)?name.slice(name.indexOf(" ")+1):itemInfo(baseId).name;
}
function copyText(button,text){
  if(!navigator.clipboard){button.textContent="복사 불가";return}
  navigator.clipboard.writeText(text).then(()=>{button.textContent="복사됨"},()=>{button.textContent="복사 불가"});
}
const sourceNames={Captured:"직접 조회",Shared:"AODP 현재",SharedHistory:"AODP 7일 평균",CapturedHistory:"내 7일 기록"};
const ageText=m=>m==null?"—":m<60?Math.round(m)+"분 전":m<1440?Math.round(m/60)+"시간 전":Math.round(m/1440)+"일 전";
async function loadChecks(){
  const host=$("checkResult"),request=++checkRequest;
  host.innerHTML='<div class="panel empty">계산 중…</div>';$("checkWords").innerHTML="";
  try{
    const rows=await api("/api/price-checks?premium="+$("checkPremium").checked+"&fresh="+$("checkFresh").value+"&shared="+$("checkShared").checked+"&sharedHours="+$("checkSharedHours").value);
    if(request!==checkRequest)return;
    checkRows=rows;
    const select=$("checkWhere"),chosen=select.value,places=[...new Set(rows.map(x=>x.buy.locationId))];
    select.innerHTML='<option value="">전체</option>'+places.map(x=>'<option value="'+esc(x)+'">'+esc(locationLabel(x))+'</option>').join("");
    select.value=places.includes(chosen)?chosen:"";
    renderChecks();
  }catch(e){if(request===checkRequest)host.innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function renderChecks(){
  const host=$("checkResult"),where=$("checkWhere").value,query=$("checkItem").value.trim(),min=Number($("checkMin").value)||0,traded=$("checkTraded").checked,odd=$("checkOdd").checked;
  const rows=checkRows.filter(x=>(!where||x.buy.locationId===where)&&x.estimatedProfitSilver>=min&&(!traded||x.blackMarketWeeklyCount>0)&&(odd||!x.suspicious)&&itemMatches(x.itemTypeId,query));
  // The market to open first: the side without a price this program saw itself (city first).
  const target=x=>x.buy.source!=="Captured"?x.buy.locationId:x.sell.locationId;
  const words=new Map();
  rows.forEach(x=>{const place=target(x),word=searchWord(x.itemTypeId),key=place+"|"+word,w=words.get(key)||{place,word,count:0,total:0};w.count++;w.total+=x.estimatedProfitSilver;words.set(key,w)});
  const top=[...words.values()].sort((a,b)=>b.total-a.total).slice(0,10);
  $("checkWords").innerHTML=top.length?'<span>먼저 검색할 것</span>'+top.map((w,i)=>'<button class="action" data-word="'+i+'">'+esc(locationLabel(w.place))+' · <b>'+esc(w.word)+'</b> ('+w.count+')</button>').join(""):"";
  $("checkWords").querySelectorAll("[data-word]").forEach(b=>b.onclick=()=>copyText(b,top[Number(b.dataset.word)].word));
  if(!rows.length){host.innerHTML='<div class="panel empty">추천할 항목이 없습니다. 설정에서 AODP 받아오기를 켜거나, 조건(가격 기준 시간, 최소 순이익)을 넓혀 보세요.</div>';return}
  host.innerHTML='<div id="checkTable"></div><p class="help-note">검색어 단추를 누르면 복사됩니다. 평균·기록 값은 지금 살 수 있는 가격이 아닙니다. "의심"은 지금 가격이 7일 평균과 3배 넘게 다른 경우입니다. 거래량은 AODP에 기록된 만큼이라 실제보다 적을 수 있습니다.</p>';
  const muted=t=>'<br><span class="muted">'+t+'</span>';
  const side=x=>number(Math.round(x.priceSilver))+muted(esc(locationLabel(x.locationId))+" · "+esc(qualityName(x.quality))+" · "+sourceNames[x.source]+" · "+ageText(x.ageMinutes));
  pagedTable($("checkTable"),"checks",[
    col("item","아이템 · 검색어",x=>itemInfo(x.itemTypeId).name,x=>itemCell(x.itemTypeId)+'<button class="action" data-copy="'+esc(searchWord(x.itemTypeId))+'">'+esc(searchWord(x.itemTypeId))+' 복사</button>'+(x.suspicious?' <span class="error">의심</span>':'')),
    numCol("buy","살 가격",x=>x.buy.priceSilver,x=>side(x.buy)),
    numCol("sell","암시장 가격",x=>x.sell.priceSilver,x=>side(x.sell)),
    numCol("profit","예상 순이익",x=>x.estimatedProfitSilver,x=>'<strong class="status-good">'+number(Math.floor(x.estimatedProfitSilver))+'</strong>'),
    numCol("percent","예상 이익률",x=>x.estimatedProfitPercent,x=>Number(x.estimatedProfitPercent).toFixed(1)+'%'),
    numCol("count","암시장 7일 거래량",x=>x.blackMarketWeeklyCount)
  ],rows,{filter:[where,query,min,traded,odd].join("|")});
}
// Delegated, so it keeps working after the table is sorted or paged.
document.addEventListener("click",e=>{const b=e.target.closest&&e.target.closest("[data-copy]");if(b)copyText(b,b.dataset.copy)});

// Shared (AODP) prices and the on/off settings.
let sharedRows=[],statusTimer=null,sharedWasRunning=false;
const locationChoices=[["3003","암시장"],["3005","칼레온"],["1002","림허스트"],["2004","브릿지워치"],["3008","마트록"],["4002","포트 스털링"],["7","더트포드"],["5003","브레실리엔"]];
const groupChoices=[["weapons","무기"],["offhands","보조장비"],["armors","갑옷"],["head","머리"],["shoes","신발"],["bags","가방"],["capes","망토"],["refined","제련 재료"],["raw","원자재"],["artefacts","아티팩트"]];
const weaponChoices=[["sword","검"],["axe","도끼"],["mace","철퇴"],["hammer","망치"],["spear","창"],["dagger","단검"],["quarterstaff","쿼터스태프"],["knuckles","격투 장갑"],["shapeshifterstaff","변신 지팡이"],["bow","활"],["crossbow","석궁"],["firestaff","화염 지팡이"],["froststaff","냉기 지팡이"],["arcanestaff","비전 지팡이"],["holystaff","신성 지팡이"],["naturestaff","자연 지팡이"],["cursestaff","저주 지팡이"]];
async function post(url,body){
  const r=await fetch(url,{method:"POST",headers:{"Content-Type":"application/json","X-AFM-Reforge":"1"},body:body===undefined?undefined:JSON.stringify(body)});
  if(!r.ok)throw new Error("요청 실패 ("+r.status+")");
  return r.status===202?null:r.json();
}
function boxes(host,choices,chosen){$(host).innerHTML=choices.map(([v,label])=>'<label class="pill"><input type="checkbox" value="'+v+'"'+(chosen.map(String).includes(String(v))?" checked":"")+' style="min-width:0"> '+label+'</label>').join("")}
const checked=host=>[...$(host).querySelectorAll("input:checked")].map(x=>x.value);
function readSettings(){
  return{captureEnabled:$("setCapture").checked,aodp:{enabled:$("setAodp").checked,server:$("setServer").value,locations:checked("setLocations"),groups:checked("setGroups"),weaponKinds:checked("setWeapons"),tiers:checked("setTiers").map(Number),enchants:checked("setEnchants").map(Number),intervalMinutes:Number($("setInterval").value)}};
}
async function estimate(){
  try{const e=await post("/api/settings/preview",readSettings());$("setEstimate").textContent="아이템 "+number(e.items)+"종 · 요청 약 "+number(e.requests)+"번"}catch(x){$("setEstimate").textContent=""}
}
async function loadSettings(){
  try{
    const data=await api("/api/settings"),s=data.settings,a=s.aodp;
    $("setCapture").checked=s.captureEnabled;$("setAodp").checked=a.enabled;$("setServer").value=a.server;$("setInterval").value=a.intervalMinutes;
    boxes("setLocations",locationChoices,a.locations);boxes("setGroups",groupChoices,a.groups);boxes("setWeapons",weaponChoices,a.weaponKinds);
    boxes("setTiers",[4,5,6,7,8].map(x=>[x,"T"+x]),a.tiers);boxes("setEnchants",[0,1,2,3,4].map(x=>[x,"."+x]),a.enchants);
    $("setStartup").checked=data.startWithWindows;$("setStartup").disabled=!data.startupSupported;
    $("setStartupNote").textContent=data.startupSupported?"이 폴더를 옮기면 다시 체크해야 합니다.":"Windows에서 AFMReforge.App.exe로 실행할 때만 바꿀 수 있습니다.";
    $("setMessage").textContent="";
    document.querySelectorAll("#page-settings .scope input,#setServer").forEach(x=>x.onchange=estimate);
    estimate();watchStatus();
  }catch(e){$("setMessage").textContent=e.message}
}
async function saveSettings(run){
  try{
    await post("/api/settings",{settings:readSettings(),startWithWindows:$("setStartup").disabled?null:$("setStartup").checked});
    if(run)await post("/api/aodp/run");
    $("setMessage").textContent="저장했습니다.";watchStatus();
  }catch(e){$("setMessage").textContent=e.message}
}
async function watchStatus(){
  clearTimeout(statusTimer);
  try{
    const s=await api("/api/aodp/status");
    const text=s.running?"받아오는 중… "+s.done+" / "+s.total:s.error?"AODP 오류: "+s.error:s.lastSucceeded?"마지막으로 받아온 시각: "+date(s.lastSucceeded)+" (아이템 "+number(s.items)+"종)":"이번 실행에서 받아온 적이 없습니다.";
    document.querySelectorAll("[data-aodp-status]").forEach(x=>x.textContent=text);
    if(sharedWasRunning&&!s.running&&state.page==="shared")loadShared();
    sharedWasRunning=s.running;
  }catch(e){}
  if(state.page==="settings"||state.page==="shared")statusTimer=setTimeout(watchStatus,2000);
}
async function runShared(){try{await post("/api/aodp/run");sharedWasRunning=true}catch(e){alert(e.message)}watchStatus()}
async function loadShared(){
  try{
    sharedRows=await api("/api/aodp/prices");
    const select=$("sharedPlace"),chosen=select.value,places=[...new Set(sharedRows.map(x=>x.locationId))];
    select.innerHTML='<option value="">전체</option>'+places.map(x=>'<option value="'+esc(x)+'">'+esc(locationLabel(x))+'</option>').join("");
    select.value=places.includes(chosen)?chosen:"";
    renderShared();watchStatus();
  }catch(e){$("sharedResult").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function renderShared(){
  const host=$("sharedResult"),query=$("sharedItem").value.trim(),place=$("sharedPlace").value;
  const rows=sharedRows.filter(x=>(!place||x.locationId===place)&&itemMatches(x.itemTypeId,query));
  if(!rows.length){host.innerHTML='<div class="panel empty">받아온 값이 없습니다. 설정에서 항목을 고르고 받아오세요.</div>';return}
  host.innerHTML='<div id="sharedTable"></div>';
  const price=(v,age)=>v>0?number(v)+' <span class="muted">'+ageText(age)+'</span>':"—";
  pagedTable($("sharedTable"),"shared",[
    col("item","아이템",x=>itemInfo(x.itemTypeId).name,x=>itemCell(x.itemTypeId)),
    col("place","도시",x=>locationLabel(x.locationId),x=>esc(locationLabel(x.locationId))),
    numCol("quality","품질",x=>x.quality,x=>esc(qualityName(x.quality))),
    numCol("sell","최저 판매 주문",x=>x.sellPriceMin||null,x=>price(x.sellPriceMin,x.sellAgeMinutes)),
    numCol("buy","최고 구매 주문",x=>x.buyPriceMax||null,x=>price(x.buyPriceMax,x.buyAgeMinutes))
  ],rows,{filter:[query,place].join("|")});
}

// Candidate list: the craft calculation for every weapon the Black Market wants.
let candData=null,candView="profit",candRequest=0,candReady=false;
async function loadCandidates(){
  if(!candReady){
    candReady=true;
    const options=["1002","2004","3008","4002","7","3005"].map(id=>'<option value="'+id+'">'+esc(locationLabel(id))+'</option>').join("");
    $("candCity").insertAdjacentHTML("beforeend",options);
    $("candBuyCity").insertAdjacentHTML("beforeend",options);
  }
  // The station fee is shared with the craft calculation screen.
  try{if(!$("candFee").dataset.loaded){$("candFee").value=localStorage.getItem("craftFee")||"0";$("candFee").dataset.loaded="1"}}catch(e){}
  try{if(!$("candNutrition").dataset.loaded){$("candNutrition").value=localStorage.getItem("nutritionFee")??"370";$("candNutrition").dataset.loaded="1"}}catch(e){}
  writePremium($("candPremium").checked);
  try{localStorage.setItem("craftFee",$("candFee").value);localStorage.setItem("nutritionFee",$("candNutrition").value)}catch(e){}
  const request=++candRequest;
  try{
    const q=new URLSearchParams({premium:$("candPremium").checked,focus:$("candFocus").checked,shared:$("candShared").checked,city:$("candCity").value,buyCity:$("candBuyCity").value,fee:Math.max(0,Number($("candFee").value)||0),nutritionFee:Math.max(0,Number($("candNutrition").value)||0)});
    const data=await api("/api/craft/candidates?"+q);
    if(request!==candRequest)return;
    candData=data;renderCandidates();
  }catch(e){$("candResult").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function setCandidateView(view){candView=view;renderCandidates()}
function renderCandidates(){
  if(!candData)return;
  const host=$("candResult"),full=x=>x.enchantmentLevel>0?x.itemTypeId+"@"+x.enchantmentLevel:x.itemTypeId;
  $("candViewProfit").classList.toggle("selected",candView==="profit");
  $("candViewTasks").classList.toggle("selected",candView==="tasks");
  $("candProfitOptions").style.display=candView==="profit"?"":"none";
  $("candViewTasks").textContent="조회 할 일 ("+number(candData.tasks.length)+")";
  $("candSummary").innerHTML='<span>암시장이 사는 무기 <b>'+number(candData.demanded)+'</b></span><span>원가 계산 가능 <b>'+number(candData.computable)+'</b></span><span>재료 부족으로 계산 불가 <b>'+number(candData.demanded-candData.computable)+'</b></span>';
  const empty=text=>host.innerHTML='<div class="panel empty">'+text+'</div>';
  if(!candData.demanded)return empty("암시장의 일반 품질 무기 구매 주문이 없습니다. 게임에서 암시장을 먼저 조회하세요.");
  if(candView==="tasks"){
    if(!candData.tasks.length)return empty("다시 조회할 항목이 없습니다.");
    return pagedTable(host,"candTasks",[
      col("item","조회할 아이템",x=>materialName(x.itemTypeId),x=>esc(materialName(x.itemTypeId))+'<span class="item-code">'+esc(x.itemTypeId)+'</span>'),
      col("where","조회할 곳",x=>x.blackMarket?"암시장 구매 주문":"도시 판매 주문"),
      col("reason","이유",x=>x.reason==="missing"?"없거나 수량 부족":"오래됨",x=>x.reason==="missing"?'<span class="status-warn">없거나 수량 부족</span>':'오래됨'),
      numCol("only","이것만 조회하면 계산",x=>x.onlyMissing),
      numCol("weapons","관련 무기",x=>x.weapons),
      numCol("sale","관련 암시장 최고가",x=>x.highestSaleSilver)
    ],candData.tasks,{filter:$("candBuyCity").value});
  }
  const query=$("candItem").value.trim(),min=Number($("candMin").value)||0,losses=$("candLosses").checked;
  const rows=candData.candidates.filter(x=>itemMatches(full(x),query)&&(losses?true:x.profitSilver>0&&x.profitSilver>=min));
  if(!rows.length)return empty(!candData.computable?"재료 가격이 모자라 계산된 무기가 없습니다. '조회 할 일'을 확인하세요.":query?"검색 결과가 없습니다.":"조건에 맞는 이익 후보가 없습니다. '손실 포함'을 켜거나 최소 순이익을 낮춰 보세요.");
  pagedTable(host,"candidates",[
    col("item","무기",x=>itemInfo(full(x)).name,x=>itemCell(full(x))),
    col("add","장바구니",x=>0,x=>addButton("craft",x.itemTypeId,x.enchantmentLevel,Math.max(1,x.sellCount))),
    numCol("total","합계 수익",x=>x.totalProfitSilver,x=>x.sellCount?'<strong class="status-good">'+number(Math.floor(x.totalProfitSilver))+'</strong>':"-"),
    numCol("sellCount","판매 가능",x=>x.sellCount,x=>x.sellCount?number(x.sellCount)+(x.sellCount>=999?"+":"")+'개'+(x.limitedByMaterials?'<span class="item-code">재료 매물 부족</span>':''):"-"),
    numCol("profit","1개 순이익",x=>x.profitSilver,x=>'<strong class="'+(x.profitSilver>0?'status-good':'error')+'">'+number(Math.floor(x.profitSilver))+'</strong>'),
    numCol("percent","이익률",x=>x.profitPercent,x=>Number(x.profitPercent).toFixed(1)+'%'),
    numCol("cost","원가",x=>x.costSilver,x=>number(Math.round(x.costSilver))+(x.usesShared?'<span class="item-code">AODP 재료값 포함</span>':'')),
    numCol("sale","암시장 가격",x=>x.saleSilver),
    numCol("qty","최고가 수량",x=>x.saleAmount),
    col("city","제작",x=>locationLabel(x.craftLocationId),x=>esc(locationLabel(x.craftLocationId))+'<span class="item-code">'+(x.pathKind==="upgrade"?"제작 후 강화":"바로 제작")+'</span>'),
    // One column for both lookups, sorted by the older one: a result is only as fresh as that.
    col("age","조회",x=>Math.max(x.saleAgeMinutes,x.materialAgeMinutes??x.saleAgeMinutes),x=>'암시장 '+ageHtml(x.saleAgeMinutes,staleBlackMarketOrder)+'<br>재료 '+(x.materialAgeMinutes==null?"-":ageHtml(x.materialAgeMinutes,staleSellOrder)))
  ],rows,{filter:[query,min,losses,$("candPremium").checked,$("candFocus").checked,$("candShared").checked,$("candCity").value,$("candBuyCity").value,$("candNutrition").value].join("|"),onRow:openCandidate});
}
// Show the material breakdown of one candidate with the same options.
function openCandidate(x){
  const city=$("candCity").value,buyCity=$("candBuyCity").value,focus=$("candFocus").checked,shared=$("candShared").checked,fee=$("candFee").value,nutrition=$("candNutrition").value;
  // Applied by openCraft after its city lists exist.
  craftPreset=()=>{$("craftItem").value=itemInfo(x.itemTypeId).name+" · "+x.itemTypeId;$("craftEnchant").value=x.enchantmentLevel;$("craftCity").value=city;$("craftBuyCity").value=buyCity;$("craftFocus").checked=focus;$("craftShared").checked=shared;$("craftFee").value=fee;$("craftNutrition").value=nutrition};
  setPage("craft");
}

// Baskets: what was picked stays in this browser; the server only prices it.
let basket={craft:[],flip:[]},basketTab="flip",basketRequest=0,basketReady=false;
try{const saved=JSON.parse(localStorage.getItem("basket")||"null");if(saved&&Array.isArray(saved.craft)&&Array.isArray(saved.flip))basket=saved}catch(e){}
function saveBasket(){try{localStorage.setItem("basket",JSON.stringify(basket))}catch(e){}}
// An entry is one item; extra is the enchantment for crafting and the Black Market quality for flips.
const basketExtra=kind=>kind==="craft"?"enchantmentLevel":"quality";
const basketFind=(kind,item,extra)=>basket[kind].findIndex(x=>x.itemTypeId===item&&Number(x[basketExtra(kind)])===Number(extra));
function addButton(kind,item,extra,count){
  const added=basketFind(kind,item,extra)>=0;
  return '<button class="action" onclick="event.stopPropagation();addToBasket(this,\''+kind+'\',\''+esc(item)+'\','+Number(extra)+','+Number(count)+')">'+(added?"담김":"담기")+'</button>';
}
function addToBasket(button,kind,item,extra,count){
  if(basketFind(kind,item,extra)<0){
    basket[kind].push({itemTypeId:item,[basketExtra(kind)]:extra,count:Math.min(999,Math.max(1,count||1))});
    saveBasket();
  }
  basketTab=kind;button.textContent="담김";
}
function setBasketTab(tab){basketTab=tab;loadBasket()}
function clearBasket(){
  if(!basket[basketTab].length||!confirm((basketTab==="craft"?"제작":"암시장")+" 장바구니를 비울까요?"))return;
  basket[basketTab]=[];saveBasket();loadBasket();
}
function setBasketCount(index,value){basket[basketTab][index].count=Math.min(999,Math.max(1,Math.floor(Number(value)||1)));saveBasket();loadBasket()}
function removeBasket(index){basket[basketTab].splice(index,1);saveBasket();loadBasket()}
async function loadBasket(){
  if(!basketReady){
    basketReady=true;
    const options=["1002","2004","3008","4002","7","3005"].map(id=>'<option value="'+id+'">'+esc(locationLabel(id))+'</option>').join("");
    $("basketCity").insertAdjacentHTML("beforeend",options);
    $("basketBuyCity").insertAdjacentHTML("beforeend",options);
    try{$("basketFee").value=localStorage.getItem("craftFee")||"0";$("basketNutrition").value=localStorage.getItem("nutritionFee")??"370"}catch(e){}
  }
  const craft=basketTab==="craft",host=$("basketResult"),request=++basketRequest;
  writePremium($("basketPremium").checked);
  try{localStorage.setItem("craftFee",$("basketFee").value);localStorage.setItem("nutritionFee",$("basketNutrition").value)}catch(e){}
  $("basketTabCraft").classList.toggle("selected",craft);$("basketTabFlip").classList.toggle("selected",!craft);
  $("basketTabCraft").textContent="제작 장바구니 ("+basket.craft.length+")";$("basketTabFlip").textContent="암시장 장바구니 ("+basket.flip.length+")";
  $("basketCraftOptions").style.display=craft?"":"none";
  $("basketNotice").innerHTML=(craft
    ?'재료를 사서 만든 뒤 암시장에 파는 목록입니다. 같은 재료는 합쳐서 싼 매물부터 계산합니다. 살 수량은 반환을 빼지 않은 <b>전체 필요 수량</b>입니다. 살 사람이 없는 개수는 <b>판매액 0</b>으로 계산하니, 개수를 늘리면 손해로 표시될 수 있습니다.'
    :'도시에서 완성품을 사서 암시장에 파는 목록입니다. 이익이 남는 개수까지만 계산합니다.')+' 위에 담은 것부터 싼 매물을 가져갑니다. <b>최소 판매가</b>보다 암시장 가격이 낮으면 손해입니다. 운송 위험은 반영하지 않습니다.';
  const entries=basket[basketTab];
  if(!entries.length){$("basketSummary").innerHTML="";host.innerHTML='<div class="panel empty">담은 항목이 없습니다. <b>'+(craft?"제작 후보":"암시장 차익 탐색")+'</b> 목록에서 "담기"를 누르세요.</div>';return}
  try{
    const body={entries,premium:$("basketPremium").checked};
    if(craft)Object.assign(body,{focus:$("basketFocus").checked,city:$("basketCity").value,buyCity:$("basketBuyCity").value,fee:Math.max(0,Number($("basketFee").value)||0),nutritionFee:Math.max(0,Number($("basketNutrition").value)||0),shared:$("basketShared").checked});
    const response=await fetch("/api/basket/"+basketTab,{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify(body)});
    if(!response.ok)throw new Error(await response.text());
    const plan=await response.json();
    if(request===basketRequest)renderBasket(plan,craft);
  }catch(e){if(request===basketRequest)host.innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function renderBasket(plan,craft){
  const silver=v=>v==null?"-":number(Math.round(v));
  const profit=v=>v==null?"-":'<strong class="'+(v>0?'status-good':'error')+'">'+silver(v)+'</strong>';
  const copy=word=>'<button class="action" onclick="copyText(this,this.dataset.word)" data-word="'+esc(word)+'">'+esc(word)+' 복사</button>';
  const table=(title,head,rows)=>'<div class="section panel"><div class="section-head" style="padding:14px 16px 0"><h2>'+title+'</h2></div><div class="table-wrap"><table><thead><tr>'+head.map(x=>'<th>'+x+'</th>').join("")+'</tr></thead><tbody>'+rows+'</tbody></table></div></div>';
  $("basketSummary").innerHTML='<span>총 구매·제작비 <b>'+silver(plan.costSilver)+'</b></span><span>세후 판매액 <b>'+silver(plan.revenueSilver)+'</b></span><span>예상 순이익 '+profit(plan.profitSilver)+'</span>'+
    (plan.incompleteItems?'<span class="status-warn">매물이 모자라 합계에서 뺀 항목 <b>'+plan.incompleteItems+'</b></span>':'');
  // Rows come back in basket order; an entry without a recipe is skipped by the server.
  const items=plan.items.map(x=>{
    const id=craft?x.itemTypeId.split("@")[0]:x.itemTypeId,extra=craft?x.enchantmentLevel:x.quality,index=basketFind(basketTab,id,extra);
    const short=x.planned<x.wanted?'<span class="item-code status-warn">이익이 남는 매물 '+x.planned+'개</span>':(x.sellable<x.planned?'<span class="item-code status-warn">살 사람 '+x.sellable+'개</span>':'');
    return '<tr><td>'+itemCell(x.itemTypeId)+copy(searchWord(x.itemTypeId))+'</td>'+(craft?'':'<td>'+esc(qualityName(x.quality))+' 이상</td>')+
      '<td><input type="number" min="1" max="999" value="'+x.wanted+'" style="width:70px" onchange="setBasketCount('+index+',this.value)">'+short+'</td>'+
      (craft?'<td>'+esc(locationLabel(x.craftLocationId))+'<span class="item-code">'+(x.pathKind==="upgrade"?"제작 후 강화":"바로 제작")+'</span></td>':'')+
      '<td>'+(x.costSilver==null?'<span class="status-warn">'+(craft?"재료 부족":"이익 매물 없음")+'</span>':silver(x.costSilver))+'</td><td><b>'+silver(x.minSalePriceSilver)+'</b></td><td>'+silver(x.revenueSilver)+'</td><td>'+profit(x.profitSilver)+'</td>'+
      '<td>'+(x.saleAgeMinutes==null?"-":ageHtml(x.saleAgeMinutes,staleBlackMarketOrder))+'</td><td><button class="action" onclick="removeBasket('+index+')">빼기</button></td></tr>';
  }).join("");
  const cities=[...new Set(plan.purchases.map(x=>x.locationId))];
  const buying=cities.map(city=>{
    const lines=plan.purchases.filter(x=>x.locationId===city);
    return table(esc(locationLabel(city))+'에서 살 것 · '+silver(lines.reduce((s,x)=>s+x.costSilver,0))+' 실버',
      [craft?"재료":"완성품","검색어","수량","평균 단가","최고 단가 (이 값까지)","금액","조회"],
      lines.map(x=>{
        const name=craft?materialName(x.itemTypeId):itemInfo(x.itemTypeId).name,word=craft?itemInfo(x.itemTypeId.replace(/_LEVEL[1-4]/,"").split("@")[0]).name:searchWord(x.itemTypeId);
        return '<tr><td>'+esc(name)+(craft?"":' <span class="muted">'+esc(qualityName(x.quality))+'</span>')+'<span class="item-code">'+esc(x.itemTypeId)+(x.usesShared?' · AODP 값 (수량 미확인)':'')+'</span></td><td>'+copy(word)+'</td><td><b>'+number(x.amount)+'</b></td><td>'+silver(x.costSilver/x.amount)+'</td><td>'+silver(x.highestPriceSilver)+'</td><td>'+silver(x.costSilver)+'</td><td>'+ageHtml(x.ageMinutes,staleSellOrder)+'</td></tr>';
      }).join(""));
  }).join("");
  const missing=plan.materials.filter(x=>x.filled<x.required);
  const shortage=missing.length?table("모자란 재료 (조회 필요)",["재료","필요","조회된 매물","부족"],
    missing.map(x=>'<tr><td>'+esc(materialName(x.itemTypeId))+'</td><td>'+number(x.required)+'</td><td>'+number(x.filled)+'</td><td class="status-warn">'+number(x.required-x.filled)+'</td></tr>').join("")):"";
  const returned=plan.materials.filter(x=>x.expectedReturn>=1);
  const back=returned.length?'<p class="help-note">제작하면서 돌려받는 평균 예상량: '+returned.map(x=>esc(materialName(x.itemTypeId))+' 약 '+number(Math.floor(x.expectedReturn))+'개').join(", ")+'. 원가에는 이미 반영했습니다.</p>':"";
  $("basketResult").innerHTML=table(craft?"만들 것":"팔 것",["아이템",...(craft?[]:["품질"]),"개수",...(craft?["제작"]:[]),"원가","개당 최소 판매가","세후 판매액","순이익","암시장 조회",""],items)+shortage+buying+back;
}

// Buying in one market and selling in another, with instant or own orders on each side.
let tradeData=null,tradeRequest=0,tradeReady=false;
async function loadTrades(){
  if(!tradeReady){
    tradeReady=true;
    const option=id=>'<option value="'+id+'">'+esc(locationLabel(id))+'</option>';
    const cities=["1002","2004","3008","4002","7","3005","5003"];
    $("tradeFrom").insertAdjacentHTML("beforeend",cities.map(option).join(""));
    $("tradeTo").insertAdjacentHTML("beforeend",[...cities,"3003"].map(option).join(""));
  }
  // The Black Market only offers buy orders to sell into.
  if($("tradeTo").value==="3003")$("tradeSell").value="instant";
  writePremium($("tradePremium").checked);
  const request=++tradeRequest;
  try{
    const q=new URLSearchParams({from:$("tradeFrom").value,to:$("tradeTo").value,buy:$("tradeBuy").value,sell:$("tradeSell").value,premium:$("tradePremium").checked,losses:$("tradeLosses").checked});
    const [data,categories]=await Promise.all([api("/api/city-trades?"+q),itemCategories||api("/api/item-categories")]);
    if(request!==tradeRequest)return;
    tradeData=data;itemCategories=categories;renderTrades();
  }catch(e){$("tradeResult").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function renderTrades(){
  if(!tradeData)return;
  const host=$("tradeResult"),full=x=>x.itemTypeId;
  const buyOrder=$("tradeBuy").value==="order",sellOrder=$("tradeSell").value==="order";
  $("tradeWarning").style.display=buyOrder||sellOrder?"":"none";
  const counts=tradeData.trades.reduce((m,x)=>{const k=categoryOf(x.itemTypeId)[0];return m.set(k,(m.get(k)||0)+1)},new Map());
  fillSelect($("tradeCategory"),Object.keys(groupCategoryNames).filter(k=>counts.has(k)).map(k=>[k,groupCategoryNames[k],counts.get(k)]),tradeData.trades.length);
  const category=$("tradeCategory").value,tier=$("tradeTier").value,query=$("tradeItem").value.trim(),min=Number($("tradeMin").value)||0;
  const rows=tradeData.trades.filter(x=>(!category||categoryOf(x.itemTypeId)[0]===category)&&(!tier||x.itemTypeId.startsWith("T"+tier+"_"))&&itemMatches(full(x),query)&&(min<=0||x.profitPercent>=min));
  $("tradeSummary").innerHTML='<span>비교한 아이템·품질 <b>'+number(tradeData.compared)+'</b></span><span>표시 <b>'+number(rows.length)+'</b></span>';
  if(!rows.length){
    host.innerHTML='<div class="panel empty">'+(!tradeData.compared
      ?'비교할 데이터가 없습니다. 사는 곳에서는 <b>'+(buyOrder?"구매 주문":"판매 주문")+'</b>을, 파는 곳에서는 <b>'+(sellOrder?"판매 주문":"구매 주문")+'</b>을 게임에서 조회하세요.'
      :'조건에 맞는 거래가 없습니다. 검색 조건을 줄이거나 "손해 보는 조합도 보기"를 켜 보세요.')+'</div>';
    return;
  }
  const where=(id,value)=>'<b>'+number(value)+'</b><span class="item-code">'+esc(locationLabel(id))+'</span>';
  pagedTable(host,"trades",[
    col("item","아이템",x=>itemInfo(full(x)).name,x=>itemCell(full(x))),
    numCol("quality","품질",x=>x.qualityLevel,x=>esc(qualityName(x.qualityLevel))),
    numCol("buy",buyOrder?"구매 주문가":"구매가",x=>x.buyPriceSilver,x=>where(x.buyLocationId,x.buyPriceSilver)),
    numCol("sell",sellOrder?"판매 주문가":"판매가",x=>x.sellPriceSilver,x=>where(x.sellLocationId,x.sellPriceSilver)),
    numCol("fee","수수료·세금",x=>x.feeSilver,x=>number(Math.round(x.feeSilver))),
    numCol("profit","순이익",x=>x.profitSilver,x=>'<strong class="'+(x.profitSilver>0?'status-good':'error')+'">'+number(Math.floor(x.profitSilver))+'</strong>'),
    numCol("percent","이익률",x=>x.profitPercent,x=>Number(x.profitPercent).toFixed(1)+'%'),
    numCol("qty","수량",x=>x.amount,x=>x.amount==null?"—":number(x.amount)),
    numCol("buyAge","구매 조회",x=>x.buyAgeMinutes,x=>ageHtml(x.buyAgeMinutes,staleSellOrder)),
    numCol("sellAge","판매 조회",x=>x.sellAgeMinutes,x=>ageHtml(x.sellAgeMinutes,x.sellLocationId==="3003"?staleBlackMarketOrder:staleSellOrder))
  ],rows,{filter:[category,tier,query,min,$("tradeFrom").value,$("tradeTo").value,$("tradeBuy").value,$("tradeSell").value,$("tradeLosses").checked,$("tradePremium").checked].join("|")});
}

async function loadDiagnostics(){
  try{
    const x=await api("/api/diagnostics");
    const rows=[
      ["수집 코어",x.afmCoreStatus],
      ["수신기",x.receiverStatus],
      ["마지막 응답 종류",x.lastResponseKind],
      ["마지막 응답 시각",date(x.lastResponseTime)],
      ["마지막 응답 기록 수",number(x.lastResponseRecordCount)],
      ["마지막 변환 기록 수",number(x.lastAdapterRecordCount)],
      ["마지막 수집 ID",x.lastObservationId||"미확인"],
      ["마지막 수집 기록 수",number(x.lastObservationRecordCount)],
      ["마지막 저장 건수",number(x.lastPersistenceCount)],
      ["마지막 오류",x.lastError||"없음"]
    ];
    $("diagnosticsView").innerHTML='<div class="panel"><div class="kv">'+rows.map(([k,v])=>'<div>'+esc(k)+'</div><div class="'+(String(v).includes("UNKNOWN")?"muted":"")+'">'+esc(v)+'</div>').join("")+'</div></div>';
  }catch(e){$("diagnosticsView").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}

async function loadOverview(){
  try{
    const x=await api("/api/overview");
    const status=await api("/api/status");
    $("storageInfo").innerHTML='<strong>데이터 저장 위치</strong><div class="mono" style="margin-top:8px;word-break:break-all">'+esc(status.databasePath)+'</div><div class="muted" style="margin-top:8px">앱을 새 폴더에 다시 설치해도 이 파일은 유지됩니다. 데이터 백업이 필요하면 프로그램을 종료한 뒤 위 DB 파일을 별도 위치에 복사하세요.</div>';
    $("overviewCards").innerHTML=[
      ["수집 횟수",x.observations],["저장된 주문 기록",x.records],["아이템 종류",x.itemTypes],["조회한 지역",x.locations],
      ["마지막 수집",date(x.latestCapturedAt)],["실행 모드",x.environment==="DEMO"?"데모":"저장 데이터"]
    ].map(([l,v])=>'<div class="card"><div class="label">'+esc(l)+'</div><div class="value" style="font-size:'+(l==="실행 모드"||l==="마지막 수집"?"16px":"25px")+'">'+esc(v)+'</div></div>').join("");
    const rk=x.responseKinds||{}; $("responseKinds").innerHTML=Object.keys(rk).length?Object.entries(rk).map(([k,v])=>'<span class="pill" style="margin-right:6px">'+esc(kindName(k))+' '+number(v)+'</span>').join(""):'<span class="muted">저장된 수집 기록이 없습니다.</span>';
  }catch(e){$("overviewCards").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function scopeHtml(s){
  if(!s)return '<span class="muted">—</span>';
  return '<div class="scope">'+[
    ["아이템",s.itemTypes,x=>itemInfo(x).name],["도시",s.locations,locationLabel],["품질",s.qualities,qualityName],["인챈트",s.enchantments,enchantName],["주문 유형",s.auctionTypes,orderName]
  ].map(([k,v,name])=>'<div class="scope-row"><b>'+k+'</b><div class="list">'+arr(v).map(x=>'<span class="pill">'+esc(name(x))+'</span>').join("")+'</div></div>').join("")+'</div>';
}
async function loadObservations(){
  if(state.selectedObservation)return;
  const rows=await api("/api/observations?limit=100000");
  const host=$("observationList");
  if(!rows.length){host.innerHTML='<div class="panel empty">수집 기록이 없습니다.<br><span class="muted">알비온과 수집을 실행한 뒤 시장을 조회하세요.</span></div>';return}
  pagedTable(host,"observations",[
    col("id","수집 ID",x=>x.observationId,x=>'<span class="mono">'+esc(x.observationId)+'</span>'),
    dateCol("capturedAt","수집 시각",x=>x.capturedAt),
    col("kind","종류",x=>kindName(x.responseKind),x=>'<span class="pill">'+esc(kindName(x.responseKind))+'</span>'),
    numCol("count","기록 수",x=>x.recordCount),
    col("scope","범위",x=>scopeSummary(x.scope),x=>scopeSummary(x.scope))
  ],rows,{onRow:x=>openObservation(x.observationId)});
}
// Display names for stored codes. The stored values themselves are unchanged.
const qualityNames={1:"일반",2:"좋음",3:"뛰어남",4:"우수함",5:"걸작"};
function qualityName(q){return qualityNames[Number(q)]||(q==null||q===""?"—":String(q))}
function enchantName(e){return e==null||e===""?"—":"."+e}
function orderName(t){return [1,"1","Offer"].includes(t)?"판매 주문":[2,"2","Request"].includes(t)?"구매 주문":String(t??"—")}
function kindName(k){return ({Offers:"판매 주문 조회",Requests:"구매 주문 조회",LoadoutOffers:"장비 세트 판매 주문 조회"})[k]||k}
function scopeSummary(s){if(!s)return"—";return ["아이템 "+s.itemTypes?.length+"종","도시 "+s.locations?.length+"곳","품질 "+s.qualities?.length+"종","인챈트 "+s.enchantments?.length+"종"].join(" · ")}
async function openObservation(id){
  state.selectedObservation=id;
  const x=await api("/api/observations/"+id);
  $("observationList").classList.add("hide"); $("observationDetail").classList.remove("hide");
  $("observationDetail").innerHTML='<button class="action back" onclick="closeObservation()">← 수집 기록으로</button>'+
    '<div class="detail"><div class="panel"><div class="section-head" style="padding:16px"><h2>수집 정보</h2></div><div class="kv">'+
    '<div>수집 ID</div><div class="mono">'+esc(x.observationId)+'</div><div>종류</div><div>'+esc(kindName(x.responseKind))+'</div><div>수집 시각</div><div>'+date(x.capturedAt)+'</div><div>기록 수</div><div>'+number(x.recordCount)+'</div></div></div>'+
    '<div class="panel"><div class="section-head" style="padding:16px"><h2>수집 범위</h2></div><div style="padding:16px">'+scopeHtml(x.scope)+'</div></div></div>'+
    '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>주문 기록</h2></div><div id="observationRecords" style="padding:12px"></div></div>';
  showRecords($("observationRecords"),"observationRecords",x.records||[],{filter:x.observationId});
}
function closeObservation(){state.selectedObservation=null;$("observationDetail").classList.add("hide");$("observationList").classList.remove("hide");loadObservations()}

const itemBaseNames={MAIN_SWORD:"한손 검",TWOHANDED_SWORD:"양손 검",CLAYMORE:"클레이모어",DUAL_SWORD:"쌍검",BOW:"활",LONGBOW:"장궁",WARBOW:"전쟁활",CROSSBOW:"석궁",MAIN_AXE:"한손 도끼",TWOHANDED_AXE:"양손 도끼",HALBERD:"미늘창",DAGGER:"단검",DAGGERPAIR:"쌍단검",MAIN_HAMMER:"한손 망치",TWOHANDED_HAMMER:"양손 망치",MAIN_MACE:"한손 철퇴",TWOHANDED_MACE:"양손 철퇴",FIRE:"화염 지팡이",FROST:"빙결 지팡이",ARCANE:"비전 지팡이",HOLY:"신성 지팡이",NATURE:"자연 지팡이",PLATE_ARMOR:"판금 갑옷",LEATHER_ARMOR:"가죽 갑옷",CLOTH_ARMOR:"천 갑옷",PLATE_HELMET:"판금 투구",PLATE_SHOES:"판금 신발",CAPE:"망토",BAG:"가방",POTION:"물약",MEAL:"음식"};
const tierNames={2:"초심자",3:"견습자",4:"숙련자",5:"전문가",6:"장인",7:"대가",8:"현자"};
const locationNames={
  "3003":"암시장","Black Market":"암시장","BlackMarket":"암시장",
  "2004":"브릿지워치",Bridgewatch:"브릿지워치",
  "3008":"마트록",Martlock:"마트록",
  "7":"더트포드",Thetford:"더트포드",
  "4002":"포트 스털링","Fort Sterling":"포트 스털링",
  "1002":"림허스트",Lymhurst:"림허스트",
  "3005":"칼레온 일반 시장",Caerleon:"칼레온 일반 시장",
  "5003":"브레실리엔",Brecilien:"브레실리엔"
};
const locationCanonical={
  "3003":"Black Market","Black Market":"Black Market","BlackMarket":"Black Market",
  "2004":"Bridgewatch",Bridgewatch:"Bridgewatch",
  "3008":"Martlock",Martlock:"Martlock",
  "7":"Thetford",Thetford:"Thetford",
  "4002":"Fort Sterling","Fort Sterling":"Fort Sterling",
  "1002":"Lymhurst",Lymhurst:"Lymhurst",
  "3005":"Caerleon",Caerleon:"Caerleon",
  "5003":"Brecilien",Brecilien:"Brecilien"
};
let koNames={};
const portalToCity={"301":"7","1301":"1002","2301":"2004","3301":"3008","4301":"4002","3013":"3005"};
function normalizeLocationId(id){const raw=String(id??"").trim();if(!/^\d+$/.test(raw))return raw;const n=String(Number(raw));return portalToCity[n]||n}
function itemInfo(id){const raw=String(id||"");const [baseId,enchant]=raw.split("@");const p=baseId.split("_");const t=p[0]?.match(/^T([2-8])$/);const base=p.slice(1).join("_");const n=itemBaseNames[base];const aliases=base==="MAIN_AXE"?["battleaxe","battle axe","axe"]:base==="TWOHANDED_AXE"?["greataxe","great axe","axe"]:base.includes("AXE")?["axe"]:[];const fallback=n?(t?tierNames[Number(t[1])]+"의 "+n:n):raw;const ko=koNames[baseId];return{name:ko?ko+(enchant?" ."+enchant:""):fallback,aliases,icon:raw?"https://render.albiononline.com/v1/item/"+encodeURIComponent(raw)+".png?quality=1&size=64":""}}
function normalizeSearch(value){return String(value??"").normalize("NFKC").toLocaleLowerCase().replace(/[\s_-]+/g,"").trim()}
function itemMatches(id,query){if(!query)return true;const info=itemInfo(id);const haystack=[id,info.name,...(info.aliases||[])].map(normalizeSearch);const q=normalizeSearch(query);return haystack.some(value=>value.includes(q))}
const locationAliases={"브릿지워치":"Bridgewatch","브리지워치":"Bridgewatch","bridgewatch":"Bridgewatch","마트록":"Martlock","martlock":"Martlock","더트포드":"Thetford","thetford":"Thetford","포트스털링":"Fort Sterling","fortsterling":"Fort Sterling","림허스트":"Lymhurst","lymhurst":"Lymhurst","암시장":"Black Market","blackmarket":"Black Market","칼레온":"Caerleon","caerleon":"Caerleon","브레실리엔":"Brecilien","brecilien":"Brecilien"};
function cityMatches(locationId,query){if(!query)return true;const key=locationKey(locationId);const label=locationLabel(locationId);const normalized=normalizeSearch(query);const canonical=normalizeSearch(key);const alias=locationAliases[normalized]||"";return normalizeSearch(label).includes(normalized)||canonical.includes(normalized)||(alias&&canonical===normalizeSearch(alias))||String(locationId??"").includes(query.trim())}
function populateItemSuggestions(rows){const ids=[...new Set(rows.map(x=>x.itemTypeId).filter(Boolean))].sort();$("arbItemSuggestions").innerHTML=ids.map(id=>'<option value="'+esc(id)+'" label="'+esc(itemInfo(id).name)+'"></option>').join("")}
function locationKey(id){const raw=normalizeLocationId(id);return locationCanonical[raw]||raw}
function locationLabel(id){const raw=String(id??"").trim();return locationNames[normalizeLocationId(raw)]||(raw?("미확인 지역 ("+raw+")"):"위치 정보 없음")}
function itemCell(id){const x=itemInfo(id);return '<div class="item-cell">'+(x.icon?'<img class="item-icon" loading="lazy" src="'+esc(x.icon)+'" alt="" onerror="this.style.visibility=\'hidden\'">':'')+'<div><span class="item-name">'+esc(x.name)+'</span><span class="item-code">'+esc(id||"")+'</span></div></div>'}

// Short form for wide tables; the full time is in the tooltip.
function shortDate(v){const d=new Date(v);if(!v||Number.isNaN(d.getTime()))return"—";const two=n=>String(n).padStart(2,"0");return '<span title="'+esc(date(v))+'">'+two(d.getMonth()+1)+"-"+two(d.getDate())+" "+two(d.getHours())+":"+two(d.getMinutes())+"</span>"}
const recordColumns=[
  numCol("storageRecordId","저장 ID",r=>r.storageRecordId,r=>fmt(r.storageRecordId)),
  col("orderId","주문 ID",r=>r.orderId,r=>'<span class="mono">'+fmt(r.orderId)+'</span>'),
  col("itemTypeId","아이템",r=>itemInfo(r.itemTypeId).name,r=>itemCell(r.itemTypeId)),
  col("itemGroupTypeId","아이템 그룹",r=>r.itemGroupTypeId),
  col("locationId","도시",r=>locationLabel(r.locationId),r=>esc(locationLabel(r.locationId))),
  numCol("qualityLevel","품질",r=>r.qualityLevel,r=>esc(qualityName(r.qualityLevel))),
  numCol("enchantmentLevel","인챈트",r=>r.enchantmentLevel,r=>esc(enchantName(r.enchantmentLevel))),
  numCol("unitPriceSilver","단가",r=>r.unitPriceSilver),
  numCol("amount","수량",r=>r.amount),
  col("auctionType","주문 유형",r=>orderName(r.auctionType)),
  col("expires","만료일",r=>r.expires,r=>r.expires?'<span title="'+esc(r.expires)+' (UTC)">'+esc(String(r.expires).slice(0,10))+'</span>':"—"),
  numCol("distanceFee","거리 수수료",r=>r.distanceFee,r=>fmt(r.distanceFee)),
  {...dateCol("capturedAt","수집 시각",r=>r.capturedAt),html:r=>shortDate(r.capturedAt)}
];
function showRecords(host,key,rows,opts){
  if(!rows.length){host.innerHTML='<div class="empty">이 수집에는 기록이 없습니다.</div>';return}
  pagedTable(host,key,recordColumns,rows,opts);
}
// Market groups can be narrowed by the game's shop categories.
let groupRows=null,itemCategories=null;
const groupCategoryNames={weapons:"무기",armor:"방어구",offhands:"보조 장비",bagcape:"가방·망토",crafting:"제작 재료",artefacts:"아티팩트",fragments:"룬·영혼·유물",gathering:"채집 장비",consumables:"소모품",mounts:"탈것",farming:"농사",furniture:"가구",vanity:"치장",other:"기타"};
const subCategoryNames={
  weapons:{sword:"검",axe:"도끼",mace:"메이스",hammer:"해머",spear:"창",dagger:"단검",quarterstaff:"쿼터스태프",knuckles:"전투 장갑",shapeshifterstaff:"변신 지팡이",bow:"활",crossbow:"석궁",firestaff:"화염 지팡이",froststaff:"냉기 지팡이",arcanestaff:"비전 지팡이",holystaff:"신성 지팡이",naturestaff:"자연 지팡이",cursestaff:"저주 지팡이"},
  armor:{plate_helmet:"판금 투구",leather_helmet:"가죽 두건",cloth_helmet:"천 고깔",plate_armor:"판금 갑옷",leather_armor:"가죽 재킷",cloth_armor:"천 로브",plate_shoes:"판금 장화",leather_shoes:"가죽 신발",cloth_shoes:"천 샌들"},
  offhands:{shieldtype:"방패",booktype:"마법서",torchtype:"횃불"},
  bagcape:{bags:"가방",satchels:"통찰의 자루",capes:"망토"},
  crafting:{refinedresources:"정제 재료",resources:"원재료",cityresources:"도시 자원",alchemy:"연금술 재료",fish:"생선 재료",tokens:"토큰"},
  artefacts:{weapons:"무기",offhands:"보조 장비",head:"머리",armors:"갑옷",shoes:"신발",capes:"망토",favor:"은총"},
  gathering:{wood:"벌목",rock:"채석",ore:"채광",hide:"가죽 채취",fiber:"섬유 수확",fish:"낚시",tracking:"추적"},
  consumables:{potions:"물약",food:"음식",tomes:"서적",silverbag:"은화 주머니"}
};
function groupText(k){return [locationLabel(k.locationId),qualityName(k.qualityLevel),Number(k.enchantmentLevel)?"인챈트 ."+k.enchantmentLevel:null,orderName(k.auctionType)].filter(Boolean).join(" · ")}
function categoryOf(itemTypeId){
  const entry=itemCategories?.[String(itemTypeId||"").split("@")[0]];
  if(!entry)return["other","other"];
  const [category,subCategory]=entry;
  if(["armors","head","shoes"].includes(category))return["armor",subCategory];
  if(category==="bags")return["bagcape",subCategory];
  if(category==="capes")return["bagcape","capes"];
  if(category==="artefacts"&&subCategory==="fragments")return["fragments","other"];
  return[groupCategoryNames[category]?category:"other",subCategory];
}
function subCategoryName(category,sub){return subCategoryNames[category]?.[sub]||"그 외"}
// Every option shows how many rows it holds.
function fillSelect(select,entries,total){
  const current=select.value;
  select.innerHTML='<option value="">전체 ('+number(total)+')</option>'+entries.map(([value,label,count])=>'<option value="'+esc(value)+'">'+esc(label)+' ('+number(count)+')</option>').join("");
  select.value=entries.some(x=>x[0]===current)?current:"";
}
async function loadGroups(){
  const [rows,categories]=await Promise.all([api("/api/groups?limit=100000"),itemCategories||api("/api/item-categories")]);
  groupRows=rows;itemCategories=categories;renderGroups();
}
function renderGroups(){
  if(!groupRows)return;
  const host=$("groupsList");
  const counts=(rows,key)=>rows.reduce((m,x)=>m.set(key(x),(m.get(key(x))||0)+1),new Map());
  const byCategory=counts(groupRows,x=>categoryOf(x.key.itemTypeId)[0]);
  fillSelect($("groupCategory"),Object.keys(groupCategoryNames).filter(k=>byCategory.has(k)).map(k=>[k,groupCategoryNames[k],byCategory.get(k)]),groupRows.length);
  const category=$("groupCategory").value;
  let rows=category?groupRows.filter(x=>categoryOf(x.key.itemTypeId)[0]===category):groupRows;

  const names=subCategoryNames[category];
  $("groupSubLabel").style.display=names?"":"none";
  if(names){
    const bySub=counts(rows,x=>names[categoryOf(x.key.itemTypeId)[1]]?categoryOf(x.key.itemTypeId)[1]:"other");
    fillSelect($("groupSub"),[...Object.keys(names),"other"].filter(k=>bySub.has(k)).map(k=>[k,subCategoryName(category,k),bySub.get(k)]),rows.length);
  }else $("groupSub").innerHTML='<option value="">전체</option>';
  const sub=$("groupSub").value;
  if(sub)rows=rows.filter(x=>{const s=categoryOf(x.key.itemTypeId)[1];return (names[s]?s:"other")===sub});

  const tier=$("groupTier").value,query=$("groupItem").value.trim();
  if(tier)rows=rows.filter(x=>String(x.key.itemTypeId).startsWith("T"+tier+"_"));
  if(query)rows=rows.filter(x=>itemMatches(x.key.itemTypeId,query));
  if(!rows.length){host.innerHTML='<div class="panel empty">'+(groupRows.length?"조건에 맞는 아이템이 없습니다. 분류나 검색어를 바꿔 보세요.":"분류할 데이터가 없습니다.")+'</div>';return}
  const metric=(id,title,field)=>numCol(id,title,x=>x.metrics[field]);
  pagedTable(host,"groups",[
    col("key","아이템 · 조건",x=>itemInfo(x.key.itemTypeId).name,x=>itemCell(x.key.itemTypeId)+'<span class="muted">'+esc(groupText(x.key))+'</span>'),
    numCol("count","주문 수",x=>x.recordCount),
    metric("min","최저 단가","minUnitPriceSilver"),
    metric("max","최고 단가","maxUnitPriceSilver"),
    metric("avg","평균 단가","averageUnitPriceSilver"),
    metric("amount","총 수량","totalAmount"),
    metric("notional","총 금액","totalNotionalSilver")
  ],rows,{filter:[category,sub,tier,query].join("|"),onRow:x=>openGroup(JSON.stringify(x.key))});
}
function openGroup(json){state.selectedGroup=JSON.parse(json);setPage("analysis");loadAnalysis()}
async function loadAnalysis(){
  if(!state.selectedGroup)return;
  const k=state.selectedGroup;
  const q=new URLSearchParams(k); const x=await api("/api/analysis?"+q);
  $("analysisEmpty").classList.add("hide");$("analysisView").classList.remove("hide");
  const m=x.metrics;
  $("analysisView").innerHTML='<button class="action back" onclick="setPage(\'groups\')">← 시장 분류로</button>'+
  '<div class="panel" style="padding:16px"><div class="section-head"><h2>분석 대상</h2></div><div>'+itemCell(k.itemTypeId)+esc(groupText(k))+'</div></div>'+
  '<div class="section metric-grid">'+[
  ["주문 수",m.count],["최저 단가",m.minUnitPriceSilver],["최고 단가",m.maxUnitPriceSilver],["평균 단가",m.averageUnitPriceSilver],["총 수량",m.totalAmount],["총 금액",m.totalNotionalSilver]
  ].map(([a,b])=>'<div class="metric"><small>'+a+'</small><strong>'+number(b)+'</strong></div>').join("")+'</div>'+
  '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>수집 순서별 단가</h2></div><div class="chart">'+chartHtml(x.points)+'</div></div>'+
  '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>계산에 사용한 기록</h2></div><div id="analysisPoints" style="padding:12px"></div></div>';
  showPoints($("analysisPoints"),x.points,q.toString());
}
function showPoints(host,rows,filter){
  if(!rows?.length){host.innerHTML='<div class="empty">이 조건의 기록이 없습니다.</div>';return}
  pagedTable(host,"analysisPoints",[
    numCol("id","저장 ID",r=>r.storageRecordId,r=>fmt(r.storageRecordId)),
    dateCol("capturedAt","수집 시각",r=>r.capturedAt),
    numCol("price","단가",r=>r.unitPriceSilver),
    numCol("amount","수량",r=>r.amount)
  ],rows,{filter});
}
function chartHtml(points){
  if(!points?.length)return'<div class="empty">이 조건의 기록이 없습니다.</div>';
  const vals=points.map(p=>Number(p.unitPriceSilver)).filter(Number.isFinite);if(!vals.length)return'<div class="empty">표시할 단가가 없습니다.</div>';
  const min=Math.min(...vals),max=Math.max(...vals),range=max-min||1,w=900,h=200,pad=20;
  const pts=vals.map((v,i)=>{const x=pad+(i*Math.max(1,(w-pad*2)/(Math.max(vals.length-1,1))));const y=h-pad-((v-min)/range)*(h-pad*2);return [x,y,v]});
  return'<svg viewBox="0 0 '+w+' '+h+'" role="img" aria-label="수집 순서별 단가"><line x1="'+pad+'" y1="'+(h-pad)+'" x2="'+(w-pad)+'" y2="'+(h-pad)+'" stroke="#28303d"/><polyline fill="none" stroke="#8aa7ff" stroke-width="2" points="'+pts.map(p=>p[0]+','+p[1]).join(" ")+'"/>'+pts.map(p=>'<circle cx="'+p[0]+'" cy="'+p[1]+'" r="3" fill="#8aa7ff"><title>'+number(p[2])+'</title></circle>').join("")+'</svg>';
}
function responseLabel(v){return ({Offers:"Offers 응답",Requests:"Requests 응답",LoadoutOffers:"LoadoutOffers 응답"})[v]||v}
let spreadRows=[];
async function loadPriceSpreads(){
  try{
    spreadRows=await api("/api/price-spreads?limit=100000&type="+$("spreadType").value);
    renderPriceSpreads();
  }catch(e){$("spreadList").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function renderPriceSpreads(){
  const selling=$("spreadType").value==="Offer";
  const rows=spreadRows.filter(x=>itemMatches(x.itemTypeId,$("spreadItem").value.trim()));
  const price=(value,city)=>'<b>'+number(value)+'</b><span class="item-code">'+esc(locationLabel(city))+'</span>';
  const host=$("spreadList");
  if(!rows.length){host.innerHTML='<div class="panel empty">비교할 데이터가 없습니다. 같은 아이템을 두 도시 이상에서 조회해야 합니다.</div>';return}
  pagedTable(host,"spreads",[
    col("item","아이템",x=>itemInfo(x.itemTypeId).name,x=>itemCell(x.itemTypeId)),
    numCol("quality","품질",x=>x.qualityLevel,x=>esc(qualityName(x.qualityLevel))),
    numCol("low",selling?"싸게 살 수 있는 곳":"낮게 사주는 곳",x=>x.lowestObservedUnitPriceSilver,x=>price(x.lowestObservedUnitPriceSilver,x.lowestPriceLocationId)),
    numCol("high",selling?"비싸게 팔리는 곳":"높게 사주는 곳",x=>x.highestObservedUnitPriceSilver,x=>price(x.highestObservedUnitPriceSilver,x.highestPriceLocationId)),
    numCol("spread","차이",x=>x.observedSpreadSilver,x=>'<b>'+number(x.observedSpreadSilver)+'</b><span class="item-code">'+(x.observedSpreadPercent==null?'—':Number(x.observedSpreadPercent).toFixed(1)+'%')+'</span>'),
    numCol("age","조회",x=>x.ageMinutes,x=>ageHtml(x.ageMinutes,staleSellOrder))
  ],rows,{filter:$("spreadType").value+"|"+$("spreadItem").value});
}
function locationCaptureGuide(locationRows){
  const required=[
    ["Bridgewatch","브릿지워치"],["Martlock","마트록"],["Thetford","더트포드"],
    ["Fort Sterling","포트 스털링"],["Lymhurst","림허스트"],["Black Market","암시장"]
  ];
  const counts=new Map(locationRows.map(x=>[locationKey(x.locationId),x.recordCount]));
  const known=required.map(([key,label])=>{
    const count=counts.get(key)||0;
    return '<span class="'+(count?'status-good':'status-warn')+'">'+(count?'● ':'○ ')+label+' <b>'+number(count)+'</b></span>';
  }).join("");
  const caeleonCount=counts.get("Caerleon")||0;
  const extras=caeleonCount?'<span>칼레온 일반 시장 <b>'+number(caeleonCount)+'</b></span>':"";
  const unknown=locationRows.filter(x=>x.locationId && !locationCanonical[normalizeLocationId(x.locationId)]);
  const unknownHtml=unknown.length?'<span class="status-warn">미확인 ID '+unknown.map(x=>esc(x.locationId)+' ('+number(x.recordCount)+'건)').join(', ')+'</span>':"";
  const missing=locationRows.find(x=>!x.locationId);
  const missingHtml=missing?'<span class="status-warn">위치 정보 없음 <b>'+number(missing.recordCount)+'</b></span>':"";
  return known+extras+unknownHtml+missingHtml;
}
// Older than this, an order is likely already gone (minutes).
const staleSellOrder=180, staleBlackMarketOrder=45;
function ageHtml(minutes,limit){const m=Math.floor(minutes);const text=m<60?m+"분 전":m<1440?Math.floor(m/60)+"시간 전":Math.floor(m/1440)+"일 전";return '<span class="'+(m>limit?'status-warn':'status-good')+'">'+text+(m>limit?' · 오래됨':'')+'</span>'}
function readPremium(){try{return localStorage.getItem("premium")!=="0"}catch(e){return true}}
function savePremium(){writePremium($("arbPremium").checked);loadArbitrage()}
function writePremium(on){try{localStorage.setItem("premium",on?"1":"0")}catch(e){}$("arbPremium").checked=on;$("craftPremium").checked=on;$("candPremium").checked=on;$("tradePremium").checked=on;$("basketPremium").checked=on}
// Says why the list is empty: hidden losses, the percentage filter, or no comparable data.
function emptyFlipsHtml(matched,profitable,minPercent){
  const box=(title,body)=>'<div class="panel empty"><strong style="color:var(--text)">'+title+'</strong><div class="help-note">'+body+'</div></div>';
  const button=(label,action)=>'<button class="action" onclick="'+action+'">'+label+'</button>';
  if(profitable.length)return box('이익 후보 '+number(profitable.length)+'개가 최소 이익률 '+minPercent+'%보다 낮아 숨겨졌습니다.',button('최소 이익률 0으로 보기',"$('arbMinPercent').value=0;loadArbitrage()"));
  if(matched.length)return box(number(matched.length)+'개가 있지만 모두 손해입니다.',button('손해 보는 조합 보기',"$('arbShowLosses').checked=true;loadArbitrage()"));
  return box('비교할 데이터가 없습니다.','도시 시장의 <b>판매 주문</b>과 칼레온 암시장의 <b>구매 주문</b>을 같은 아이템으로 조회해야 비교됩니다. 검색어와 도시 조건도 확인해 주세요.');
}
async function loadArbitrage(){
  const host=$("arbitrageList");
  try{
    const premium=$("arbPremium").checked;
    const [rows,locationRows]=await Promise.all([api("/api/black-market-flips?limit=5000&premium="+premium),api("/api/location-summary")]);
    populateItemSuggestions(rows);
    const query=$("arbItem").value.trim();
    const cityQuery=$("arbCity").value.trim();
    const minPercent=Math.max(0,Number($("arbMinPercent").value)||0);
    const showLosses=$("arbShowLosses").checked;
    const matched=rows.filter(x=>itemMatches(x.itemTypeId,query)&&cityMatches(x.buyLocationId,cityQuery));
    const profitable=matched.filter(x=>x.profitSilver>0);
    const candidates=showLosses?matched:profitable.filter(x=>x.profitPercent>=minPercent);
    $("arbitrageSummary").innerHTML=
      '<span>표시 <b>'+number(candidates.length)+'</b>개</span>'+
      '<span>비교한 아이템·도시 <b>'+number(matched.length)+'</b>개</span>'+
      '<span>세금 뺀 뒤 이익 <b>'+number(profitable.length)+'</b>개</span>'+
      '<span>판매세 <b>'+(premium?4:8)+'%</b></span>';
    $("arbitrageCoverage").innerHTML='<span>전체 DB 수집 현황 (관측 레코드 수)</span>'+locationCaptureGuide(locationRows);
    if(!candidates.length){host.innerHTML=emptyFlipsHtml(matched,profitable,minPercent);return}
    host.innerHTML='<div id="flipTable"></div><p class="help-note">도시의 판매 주문을 바로 사서 암시장 구매 주문에 바로 파는 경우입니다. 운송 위험은 반영하지 않으며, 주문이 남아 있는지는 게임에서 확인해야 합니다. 암시장 품질 규칙에 따라 같거나 높은 품질을 팔 수 있습니다.</p>';
    const quality=q=>' <span class="muted">'+esc(qualityName(q))+'</span>';
    pagedTable($("flipTable"),"flips",[
      col("item","아이템",x=>itemInfo(x.itemTypeId).name,x=>itemCell(x.itemTypeId)),
      col("add","장바구니",x=>0,x=>addButton("flip",x.itemTypeId,x.sellQualityLevel,x.amount)),
      col("city","살 곳",x=>locationLabel(x.buyLocationId),x=>esc(locationLabel(x.buyLocationId))),
      numCol("buy","살 가격 (판매 주문)",x=>x.buyPriceSilver,x=>number(x.buyPriceSilver)+quality(x.buyQualityLevel)),
      numCol("sell","암시장 가격 (구매 주문)",x=>x.sellPriceSilver,x=>number(x.sellPriceSilver)+quality(x.sellQualityLevel)),
      numCol("tax","세금",x=>x.taxSilver,x=>number(Math.round(x.taxSilver))),
      numCol("profit","순이익",x=>x.profitSilver,x=>'<strong class="'+(x.profitSilver>0?'status-good':'error')+'">'+number(Math.floor(x.profitSilver))+'</strong>'),
      numCol("percent","이익률",x=>x.profitPercent,x=>Number(x.profitPercent).toFixed(1)+'%'),
      numCol("qty","수량",x=>x.amount),
      // Same as the craft candidates: one column, sorted by the older of the two lookups.
      col("age","조회",x=>Math.max(x.buyAgeMinutes,x.sellAgeMinutes),x=>'암시장 '+ageHtml(x.sellAgeMinutes,staleBlackMarketOrder)+'<br>도시 '+ageHtml(x.buyAgeMinutes,staleSellOrder))
    ],candidates,{filter:[query,cityQuery,minPercent,showLosses,premium].join("|")});
  }catch(e){host.innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>';$("arbitrageCoverage").innerHTML=""}
}
function clearArbitrage(){
  $("arbItem").value="";
  $("arbCity").value="";
  $("arbMinPercent").value="0";
  $("arbShowLosses").checked=false;
  loadArbitrage();
}
// offset 0 means "from the first page"; no offset keeps the current page.
async function loadData(offset){
  const st=tableState("records");
  if(offset===0)st.page=0;
  const p=new URLSearchParams();
  [["itemTypeId","fItem"],["locationId","fLocation"],["qualityLevel","fQuality"],["enchantmentLevel","fEnchant"],["responseKind","fResponse"],["observationId","fObservation"]].forEach(([q,id])=>{if($(id).value.trim())p.set(q,$(id).value.trim())});
  if($("fFrom").value)p.set("from",new Date($("fFrom").value).toISOString());
  if($("fTo").value)p.set("to",new Date($("fTo").value).toISOString());
  if(st.sort){p.set("sort",st.sort);p.set("descending",st.desc)}
  p.set("limit",st.size);p.set("offset",st.page*st.size);
  try{
    const response=await fetch("/api/records?"+p);
    if(!response.ok)throw new Error(await response.text());
    const rows=await response.json();
    const total=Number(response.headers.get("X-Total-Count")||rows.length);
    $("dataSummary").innerHTML='';
    if(!rows.length&&total&&st.page){st.page=0;return loadData()}
    if(!rows.length){$("dataList").innerHTML='<div class="panel empty">조건에 맞는 데이터가 없습니다. 필터를 확인하거나 초기화하세요.</div>';return}
    pagedTable($("dataList"),"records",recordColumns,rows,{server:{total,reload:()=>loadData()}});
  }catch(e){$("dataSummary").innerHTML='';$("dataList").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function clearFilters(){["fItem","fLocation","fQuality","fEnchant","fResponse","fObservation","fFrom","fTo"].forEach(id=>$(id).value="");loadData(0)}
let craftItems=[],craftReady=false,craftPreset=null;
// Enchanted resources are named "T4_PLANKS_LEVEL1@1" in the name table.
function materialName(id){const level=id.match(/_LEVEL([1-4])$/);if(!level)return itemInfo(id).name;const n=koNames[id+"@"+level[1]]||koNames[id];return (n||id.replace(level[0],""))+" ."+level[1]}
function craftItemId(text){
  const q=String(text||"").trim();if(!q)return "";
  const code=q.split(" · ").pop();
  if(craftItems.includes(code))return code;
  const exact=craftItems.find(id=>itemInfo(id).name===q);
  return exact||craftItems.find(id=>itemMatches(id,q))||"";
}
async function openCraft(){
  try{
    const data=await api("/api/craft/items");
    craftItems=data.items;
    if(!craftReady){
      craftReady=true;
      $("craftItemList").innerHTML=craftItems.map(id=>'<option value="'+esc(itemInfo(id).name+" · "+id)+'"></option>').join("");
      const options=["1002","2004","3008","4002","7","3005"].map(id=>'<option value="'+id+'">'+esc(locationLabel(id))+'</option>').join("");
      $("craftCity").insertAdjacentHTML("beforeend",options);
      $("craftBuyCity").insertAdjacentHTML("beforeend",options);
      try{$("craftFee").value=localStorage.getItem("craftFee")||"0";$("craftNutrition").value=localStorage.getItem("nutritionFee")??"370"}catch(e){}
    }
    const wanted=data.wanted.map(x=>x.split("@")).map(([id,level])=>({id,level,label:itemInfo(id).name+" ."+level})).sort((x,y)=>x.label.localeCompare(y.label,"ko"));
    $("craftWanted").innerHTML='<option value="">'+(wanted.length?number(wanted.length)+'개 중에서 고르기':'아직 없습니다')+'</option>'+wanted.map(x=>'<option value="'+esc(x.id+"@"+x.level)+'">'+esc(x.label)+'</option>').join("");
    if(craftPreset){craftPreset();craftPreset=null}
    $("craftWanted").onchange=()=>{const [id,level]=$("craftWanted").value.split("@");if(!id)return;$("craftItem").value=itemInfo(id).name+" · "+id;$("craftEnchant").value=level;loadCraft()};
    loadCraft();
  }catch(e){$("craftResult").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function craftPathHtml(path,quote){
  const silver=v=>number(Math.round(v));
  const missing=path.materials.filter(m=>m.filled<m.required);
  const title=path.kind==="upgrade"?"제작 후 강화":"바로 제작";
  const head=path.totalCostSilver==null
    ?'<span class="status-warn">재료 미조회·부족 '+missing.length+'종 · 원가 계산 불가</span>'
    :'원가 <b>'+silver(path.totalCostSilver)+'</b>'+(path.profitSilver==null?' · <span class="status-warn">암시장 가격 없음</span>':' · 순이익 <b class="'+(path.profitSilver>0?'status-good':'error')+'">'+silver(path.profitSilver)+'</b> ('+Number(path.profitPercent).toFixed(1)+'%)');
  const rows=path.materials.map(m=>'<tr><td>'+esc(materialName(m.itemTypeId))+'<span class="item-code">'+esc(m.itemTypeId)+(m.usesShared?' · AODP 값':'')+'</span></td><td>'+number(m.required)+'</td><td>'+(m.filled<m.required?'<span class="status-warn">'+number(m.filled)+'개만 조회됨</span>':silver(m.costSilver/m.required))+'</td><td>'+(m.filled<m.required?'-':silver(m.costSilver))+'</td><td>'+(m.filled<m.required?'-':silver(m.netCostSilver)+(m.returnable?' <span class="muted">반환 반영</span>':''))+'</td><td>'+esc(m.locationIds.map(locationLabel).join(", ")||"-")+'</td><td>'+(m.oldestCapturedAt?ageHtml((Date.now()-Date.parse(m.oldestCapturedAt))/60000,staleSellOrder):"-")+'</td></tr>').join("");
  return '<div class="section panel"><div class="section-head" style="padding:14px 16px 0"><h2>'+title+'</h2><span>'+head+'</span></div><div class="table-wrap"><table><thead><tr><th>재료</th><th>필요</th><th>평균 단가</th><th>구매액</th><th>실제 원가</th><th>구매 도시</th><th>조회</th></tr></thead><tbody>'+rows+
    (path.feeSilver>0?'<tr><td>제작대 사용료·기타</td><td></td><td></td><td></td><td>'+silver(path.feeSilver)+'</td><td></td><td></td></tr>':'')+'</tbody></table></div></div>';
}
async function loadCraft(){
  const host=$("craftResult");
  writePremium($("craftPremium").checked);
  try{localStorage.setItem("craftFee",$("craftFee").value);localStorage.setItem("nutritionFee",$("craftNutrition").value)}catch(e){}
  const item=craftItemId($("craftItem").value);
  if(!item){host.innerHTML='<div class="panel empty">'+($("craftItem").value.trim()?'해당하는 T4~T8 무기가 없습니다.':'무기를 검색하거나 위의 목록에서 고르세요.')+'</div>';return}
  try{
    const q=new URLSearchParams({item,enchant:$("craftEnchant").value,premium:$("craftPremium").checked,focus:$("craftFocus").checked,shared:$("craftShared").checked,city:$("craftCity").value,buyCity:$("craftBuyCity").value,fee:Math.max(0,Number($("craftFee").value)||0),nutritionFee:Math.max(0,Number($("craftNutrition").value)||0)});
    const quote=await api("/api/craft/calc?"+q);
    const sale=quote.sale;
    const full=id=>quote.enchantmentLevel>0?id+"@"+quote.enchantmentLevel:id;
    host.innerHTML='<div class="panel" style="padding:16px">'+itemCell(full(quote.itemTypeId))+
      '<div class="data-summary" style="margin-top:12px"><span>제작 도시 <b>'+esc(locationLabel(quote.craftLocationId))+'</b></span><span>반환율 <b>'+(quote.returnRate*100).toFixed(1)+'%</b></span>'+
      (sale?'<span>암시장 가격 <b>'+number(sale.priceSilver)+'</b></span><span>세후 수령 <b>'+number(Math.floor(sale.netSilver))+'</b> (이 원가 아래면 이익)</span><span>구매 수량 <b>'+number(sale.amount)+'</b></span><span>암시장 조회 '+ageHtml((Date.now()-Date.parse(sale.capturedAt))/60000,staleBlackMarketOrder)+'</span>':'<span class="status-warn">암시장의 일반 품질 구매 주문이 조회되지 않았습니다.</span>')+
      (quote.higherQualityPriceSilver?'<span>참고: 더 높은 품질의 구매 주문 <b>'+number(quote.higherQualityPriceSilver)+'</b> (품질은 무작위라 계산에 넣지 않음)</span>':'')+
      '</div></div>'+quote.paths.map(p=>craftPathHtml(p,quote)).join("")+
      '<p class="help-note">반환율은 평균값입니다. 제작할 때는 필요 수량 전부를 사야 하며, 남은 재료는 다음 제작에 씁니다. 도시 보너스 수치는 공개 자료 기준이고 일일 보너스와 은신처는 반영하지 않았습니다.</p>';
  }catch(e){host.innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
$("arbPremium").checked=readPremium();$("craftPremium").checked=readPremium();$("candPremium").checked=readPremium();$("tradePremium").checked=readPremium();$("basketPremium").checked=readPremium();
// Profit alerts. The choices belong to this browser, like its sound and notification permission.
const alertDefaults={on:true,popup:true,sound:true,volume:60,desktop:false,flips:true,crafts:true,focus:false,minProfit:10000,minPercent:5,maxAge:60};
let alerts={...alertDefaults},alertStamp="",alertSeen=null,alertBusy=false,alertRun=0,audio=null;
try{Object.assign(alerts,JSON.parse(localStorage.getItem("alerts")||"{}"))}catch(e){}
const alertChecks={alertOn:"on",alertPopup:"popup",alertSound:"sound",alertDesktop:"desktop",alertFlips:"flips",alertCrafts:"crafts",alertFocus:"focus"};
const alertFields={alertVolume:"volume",alertMinProfit:"minProfit",alertMinPercent:"minPercent",alertMaxAge:"maxAge"};
for(const [id,key] of Object.entries(alertChecks))$(id).checked=alerts[key];
for(const [id,key] of Object.entries(alertFields))$(id).value=alerts[key];
function storeAlerts(){try{localStorage.setItem("alerts",JSON.stringify(alerts))}catch(e){}}
function saveAlerts(){
  for(const [id,key] of Object.entries(alertChecks))alerts[key]=$(id).checked;
  for(const [id,key] of Object.entries(alertFields))alerts[key]=Math.max(0,Number($(id).value)||0);
  storeAlerts();
  // Changed conditions start from what already qualifies, so they do not alert all at once.
  alertStamp="";alertSeen=null;alertRun++;checkAlerts();
}
async function toggleDesktopAlerts(){
  if($("alertDesktop").checked){
    const answer=window.Notification?await Notification.requestPermission():"denied";
    if(answer!=="granted"){$("alertDesktop").checked=false;$("alertMessage").textContent="브라우저에서 알림이 허용되지 않았습니다. 주소창 왼쪽의 사이트 설정에서 알림을 허용해 주세요."}
  }
  alerts.desktop=$("alertDesktop").checked;storeAlerts();
}
// Browsers play sound only after the page has been clicked once.
function unlockAudio(){
  try{audio=audio||new AudioContext();if(audio.state==="suspended")audio.resume()}catch(e){}
}
document.addEventListener("pointerdown",unlockAudio);
function playAlert(){
  if(!audio||audio.state!=="running")return false;
  [880,1175].forEach((pitch,i)=>{
    const tone=audio.createOscillator(),gain=audio.createGain(),at=audio.currentTime+i*0.18;
    tone.frequency.value=pitch;gain.gain.setValueAtTime(Math.max(0.01,alerts.volume/250),at);gain.gain.exponentialRampToValueAtTime(0.001,at+0.16);
    tone.connect(gain).connect(audio.destination);tone.start(at);tone.stop(at+0.17);
  });
  return true;
}
function showPopup(x,note){
  const host=$("popups"),card=document.createElement("div");
  card.className="panel";card.style.cssText="padding:12px 14px;border-color:#d9a64a;box-shadow:0 8px 24px #0009";
  const flip=x.kind==="flip",base=x.itemTypeId.split("@")[0],word=searchWord(x.itemTypeId);
  card.innerHTML='<div style="display:flex;justify-content:space-between;gap:8px"><b>'+(flip?"완제품 차익":"제작 수익")+' +'+number(Math.floor(x.profitSilver))+'</b><button class="action" data-close>닫기</button></div>'+
    '<div style="margin-top:6px">'+esc(itemInfo(x.itemTypeId).name)+'</div>'+
    '<div class="muted" style="font-size:12px;margin:4px 0 8px">'+esc(locationLabel(x.cityId))+(flip?"에서 구매 ":"에서 제작 · 원가 ")+number(Math.round(x.costSilver))+' → 암시장 '+number(x.salePriceSilver)+' ('+Number(x.profitPercent).toFixed(1)+'%)'+(note?'<br>'+esc(note):'')+'</div>'+
    '<button class="action" data-copy>'+esc(word)+' 복사</button> <button class="action" data-open>목록 보기</button>';
  card.querySelector("[data-close]").onclick=()=>card.remove();
  card.querySelector("[data-copy]").onclick=e=>copyText(e.target,word);
  card.querySelector("[data-open]").onclick=()=>{card.remove();if(flip){$("arbItem").value=base;setPage("arbitrage")}else{$("candItem").value=base;setPage("candidates")}};
  host.prepend(card);
  while(host.children.length>5)host.lastChild.remove();
}
const alertHelp=$("alertMessage").textContent;
function announce(found){
  const silent=alerts.sound&&!playAlert(),note=silent?"알림음이 꺼져 있었습니다. 화면을 한 번 클릭하면 다음부터 소리가 납니다.":"";
  if(alerts.popup)found.slice(0,5).reverse().forEach(x=>showPopup(x,note));
  $("alertMessage").textContent=note||alertHelp;
  if(alerts.desktop&&window.Notification&&Notification.permission==="granted"){
    const first=found[0];
    new Notification("AFM Reforge: 수익 "+found.length+"건",{body:itemInfo(first.itemTypeId).name+" +"+number(Math.floor(first.profitSilver))+(found.length>1?" 외 "+(found.length-1)+"건":""),silent:alerts.sound});
  }
}
function testAlert(){
  unlockAudio();
  setTimeout(()=>announce([{kind:"flip",itemTypeId:"T4_MAIN_SWORD",costSilver:10000,salePriceSilver:25000,profitSilver:14000,profitPercent:140,cityId:"1002"}]),100);
}
async function checkAlerts(){
  if(!alerts.on||alertBusy)return;
  alertBusy=true;
  const run=alertRun;
  try{
    const fee=key=>{try{return Math.max(0,Number(localStorage.getItem(key)??(key==="nutritionFee"?370:0))||0)}catch(e){return 0}};
    const q=new URLSearchParams({stamp:alertStamp,premium:readPremium(),focus:alerts.focus,fee:fee("craftFee"),nutritionFee:fee("nutritionFee"),flips:alerts.flips,crafts:alerts.crafts,minProfit:alerts.minProfit,minPercent:alerts.minPercent,maxAge:alerts.maxAge});
    const data=await api("/api/alerts?"+q);
    if(run!==alertRun||!data.changed)return;
    alertStamp=data.stamp;
    const first=alertSeen===null;
    if(first)alertSeen=new Map();
    // Alert once per item and city, and again only when the profit grows by a tenth.
    const found=data.alerts.filter(x=>{
      const key=x.kind+"|"+x.itemTypeId+"|"+x.cityId,before=alertSeen.get(key);
      if(before!==undefined&&x.profitSilver<=before*1.1)return false;
      alertSeen.set(key,x.profitSilver);return true;
    });
    if(!first&&found.length)announce(found);
  }catch(e){}
  finally{alertBusy=false;if(run!==alertRun)checkAlerts()}
}
// A worker keeps the timer running while the game is in front of the browser.
new Worker(URL.createObjectURL(new Blob(["setInterval(()=>postMessage(0),4000)"],{type:"text/javascript"}))).onmessage=checkAlerts;
api("/api/item-names").then(n=>{koNames=n}).catch(()=>{}).finally(()=>{if(location.hash==="#settings")setPage("settings");else loadOverview();checkAlerts()});
