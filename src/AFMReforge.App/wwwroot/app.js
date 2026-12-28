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
  $("page-"+page).classList.add("active"); $("title").textContent=({overview:"대시보드",observations:"수집 기록",groups:"시장 분류",analysis:"상세 분석",spreads:"가격 차이 후보",data:"원시 데이터",diagnostics:"진단 정보"})[page]||page;
  if(page==="overview")loadOverview(); if(page==="observations")loadObservations(); if(page==="groups")loadGroups(); if(page==="spreads")loadPriceSpreads(); if(page==="arbitrage")loadArbitrage(); if(page==="data")loadData(0); if(page==="diagnostics")loadDiagnostics();
}
document.querySelectorAll(".nav button").forEach(b=>b.onclick=()=>setPage(b.dataset.page));
async function loadDiagnostics(){
  try{
    const x=await api("/api/diagnostics");
    const rows=[
      ["AFM Core",x.afmCoreStatus],
      ["Receiver",x.receiverStatus],
      ["Last Response Kind",x.lastResponseKind],
      ["Last Response Time",date(x.lastResponseTime)],
      ["Last Response Record Count",number(x.lastResponseRecordCount)],
      ["Last Adapter Record Count",number(x.lastAdapterRecordCount)],
      ["Last Observation ID",x.lastObservationId||"UNKNOWN"],
      ["Last Observation Record Count",number(x.lastObservationRecordCount)],
      ["Last Persistence Count",number(x.lastPersistenceCount)],
      ["Last Error",x.lastError||"NONE"]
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
      ["Stored Observations",x.observations],["Stored Records",x.records],["Known Item Types",x.itemTypes],["Known Locations",x.locations],
      ["Latest Captured At",date(x.latestCapturedAt)],["Environment",x.environment]
    ].map(([l,v])=>'<div class="card"><div class="label">'+esc(l)+'</div><div class="value" style="font-size:'+(l==="Environment"?"14px":"25px")+'">'+esc(v)+'</div></div>').join("");
    const rk=x.responseKinds||{}; $("responseKinds").innerHTML=Object.keys(rk).length?Object.entries(rk).map(([k,v])=>'<span class="pill" style="margin-right:6px">'+esc(k)+' '+number(v)+'</span>').join(""):'<span class="muted">No stored observations yet.</span>';
  }catch(e){$("overviewCards").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function scopeHtml(s){
  if(!s)return '<span class="muted">—</span>';
  return '<div class="scope">'+[
    ["Items",s.itemTypes],["Locations",s.locations],["Qualities",s.qualities],["Enchantments",s.enchantments],["Auction Types",s.auctionTypes]
  ].map(([k,v])=>'<div class="scope-row"><b>'+k+'</b><div class="list">'+arr(v).map(x=>'<span class="pill">'+esc(x)+'</span>').join("")+'</div></div>').join("")+'</div>';
}
async function loadObservations(){
  if(state.selectedObservation)return;
  const rows=await api("/api/observations?limit=100");
  $("observationList").innerHTML=rows.length?'<div class="panel table-wrap"><table><thead><tr><th>ObservationId</th><th>Captured At</th><th>Response Kind</th><th>Records</th><th>Scope</th></tr></thead><tbody>'+
    rows.map(x=>'<tr class="clickable" onclick="openObservation(\''+x.observationId+'\')"><td class="mono">'+esc(x.observationId)+'</td><td>'+date(x.capturedAt)+'</td><td><span class="pill">'+esc(x.responseKind)+'</span></td><td>'+number(x.recordCount)+'</td><td>'+scopeSummary(x.scope)+'</td></tr>').join("")+
    '</tbody></table></div>':'<div class="panel empty">No observations yet.<br><span class="muted">Start Albion + AFM capture to collect observed market data.</span></div>';
}
function scopeSummary(s){if(!s)return"—";return [s.itemTypes?.length+" item(s)",s.locations?.length+" location(s)",s.qualities?.length+" quality value(s)",s.enchantments?.length+" enchantment value(s)"].join(" · ")}
async function openObservation(id){
  state.selectedObservation=id;
  const x=await api("/api/observations/"+id);
  $("observationList").classList.add("hide"); $("observationDetail").classList.remove("hide");
  $("observationDetail").innerHTML='<button class="action back" onclick="closeObservation()">← Back to observations</button>'+
    '<div class="detail"><div class="panel"><div class="section-head" style="padding:16px"><h2>Observation</h2></div><div class="kv">'+
    '<div>ObservationId</div><div class="mono">'+esc(x.observationId)+'</div><div>Response Kind</div><div>'+esc(x.responseKind)+'</div><div>Captured At</div><div>'+date(x.capturedAt)+'</div><div>Record Count</div><div>'+number(x.recordCount)+'</div></div></div>'+
    '<div class="panel"><div class="section-head" style="padding:16px"><h2>Observation Scope</h2></div><div style="padding:16px">'+scopeHtml(x.scope)+'</div></div></div>'+
    '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>Observed Records</h2></div>'+recordTable(x.records)+'</div>';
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
function itemInfo(id){const raw=String(id||"");const p=raw.split("_");const t=p[0]?.match(/^T([2-8])$/);const base=p.slice(1).join("_");const n=itemBaseNames[base];const aliases=base==="MAIN_AXE"?["battleaxe","battle axe","axe"]:base==="TWOHANDED_AXE"?["greataxe","great axe","axe"]:base.includes("AXE")?["axe"]:[];return{name:n?(t?tierNames[Number(t[1])]+"의 "+n:n):raw,aliases,icon:raw?"https://render.albiononline.com/v1/item/"+encodeURIComponent(raw)+".png?quality=1&size=64":""}}
function normalizeSearch(value){return String(value??"").normalize("NFKC").toLocaleLowerCase().replace(/[\\s_-]+/g,"").trim()}
function itemMatches(id,query){if(!query)return true;const info=itemInfo(id);const haystack=[id,info.name,...(info.aliases||[])].map(normalizeSearch);const q=normalizeSearch(query);return haystack.some(value=>value.includes(q))}
const locationAliases={"브릿지워치":"Bridgewatch","브리지워치":"Bridgewatch","bridgewatch":"Bridgewatch","마트록":"Martlock","martlock":"Martlock","더트포드":"Thetford","thetford":"Thetford","포트스털링":"Fort Sterling","fortsterling":"Fort Sterling","림허스트":"Lymhurst","lymhurst":"Lymhurst","암시장":"Black Market","blackmarket":"Black Market","칼레온":"Caerleon","caerleon":"Caerleon","브레실리엔":"Brecilien","brecilien":"Brecilien"};
function cityMatches(locationId,query){if(!query)return true;const key=locationKey(locationId);const label=locationLabel(locationId);const normalized=normalizeSearch(query);const canonical=normalizeSearch(key);const alias=locationAliases[normalized]||"";return normalizeSearch(label).includes(normalized)||canonical.includes(normalized)||(alias&&canonical===normalizeSearch(alias))||String(locationId??"").includes(query.trim())}
function populateItemSuggestions(rows){const ids=[...new Set(rows.map(x=>x.itemTypeId).filter(Boolean))].sort();$("arbItemSuggestions").innerHTML=ids.map(id=>'<option value="'+esc(id)+'" label="'+esc(itemInfo(id).name)+'"></option>').join("")}
function locationKey(id){const raw=String(id??"").trim();return locationCanonical[raw]||locationCanonical[raw.replace(/^0+(?=\d)/,"")]||raw}
function locationLabel(id){const raw=String(id??"").trim();return locationNames[raw]||locationNames[raw.replace(/^0+(?=\\d)/,"")]||(raw?("미확인 지역 ("+raw+")"):"위치 정보 없음")}
function itemCell(id){const x=itemInfo(id);return '<div class="item-cell">'+(x.icon?'<img class="item-icon" loading="lazy" src="'+esc(x.icon)+'" alt="" onerror="this.style.visibility=\'hidden\'">':'')+'<div><span class="item-name">'+esc(x.name)+'</span><span class="item-code">'+esc(id||"")+'</span></div></div>'}

function recordTable(rows){
  if(!rows?.length)return'<div class="empty">No records in this observation.</div>';
  return'<div class="table-wrap"><table><thead><tr><th>저장 ID</th><th>주문 ID</th><th>아이템</th><th>아이템 그룹</th><th>도시</th><th>품질</th><th>인챈트</th><th>단가</th><th>수량</th><th>주문 유형</th><th>만료</th><th>거리 수수료</th><th>수집 시각</th></tr></thead><tbody>'+
  rows.map(r=>'<tr><td>'+fmt(r.storageRecordId)+'</td><td class="mono">'+fmt(r.orderId)+'</td><td>'+itemCell(r.itemTypeId)+'</td><td>'+fmt(r.itemGroupTypeId)+'</td><td>'+esc(locationLabel(r.locationId))+'</td><td>'+fmt(r.qualityLevel)+'</td><td>'+fmt(r.enchantmentLevel)+'</td><td>'+number(r.unitPriceSilver)+'</td><td>'+number(r.amount)+'</td><td>'+fmt(r.auctionType)+'</td><td>'+fmt(r.expires)+'</td><td>'+fmt(r.distanceFee)+'</td><td>'+date(r.capturedAt)+'</td></tr>').join("")+
  '</tbody></table></div>';
}
async function loadGroups(){
  const rows=await api("/api/groups?limit=200");
  $("groupsList").innerHTML=rows.length?'<div class="panel table-wrap"><table><thead><tr><th>Grouping Key</th><th>Records</th><th>Min Observed Unit Price</th><th>Max Observed Unit Price</th><th>Average Observed Unit Price</th><th>Total Observed Amount</th><th>Total Observed Notional</th></tr></thead><tbody>'+
  rows.map(x=>'<tr class="clickable" onclick="openGroup('+JSON.stringify(JSON.stringify(x.key))+')"><td class="mono">'+esc(x.key.itemTypeId)+' · '+esc(x.key.locationId)+' · Q'+esc(x.key.qualityLevel)+' · E'+esc(x.key.enchantmentLevel)+' · '+esc(x.key.auctionType)+'</td><td>'+number(x.recordCount)+'</td><td>'+number(x.metrics.minUnitPriceSilver)+'</td><td>'+number(x.metrics.maxUnitPriceSilver)+'</td><td>'+number(x.metrics.averageUnitPriceSilver)+'</td><td>'+number(x.metrics.totalAmount)+'</td><td>'+number(x.metrics.totalNotionalSilver)+'</td></tr>').join("")+
  '</tbody></table></div>':'<div class="panel empty">No groups available.</div>';
}
function openGroup(json){state.selectedGroup=JSON.parse(json);setPage("analysis");loadAnalysis()}
async function loadAnalysis(){
  if(!state.selectedGroup)return;
  const k=state.selectedGroup;
  const q=new URLSearchParams(k); const x=await api("/api/analysis?"+q);
  $("analysisEmpty").classList.add("hide");$("analysisView").classList.remove("hide");
  const m=x.metrics;
  $("analysisView").innerHTML='<button class="action back" onclick="setPage(\'groups\')">← Back to groups</button>'+
  '<div class="panel" style="padding:16px"><div class="section-head"><h2>Grouping Key</h2></div><div class="mono">'+esc(k.itemTypeId)+' · '+esc(k.locationId)+' · Q'+esc(k.qualityLevel)+' · E'+esc(k.enchantmentLevel)+' · '+esc(k.auctionType)+'</div></div>'+
  '<div class="section metric-grid">'+[
  ["Count",m.count],["Minimum Observed Unit Price",m.minUnitPriceSilver],["Maximum Observed Unit Price",m.maxUnitPriceSilver],["Average Observed Unit Price",m.averageUnitPriceSilver],["Total Observed Amount",m.totalAmount],["Total Observed Notional",m.totalNotionalSilver]
  ].map(([a,b])=>'<div class="metric"><small>'+a+'</small><strong>'+number(b)+'</strong></div>').join("")+'</div>'+
  '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>Observed Unit Price Over Captured Records</h2></div><div class="chart">'+chartHtml(x.points)+'</div></div>'+
  '<div class="section panel"><div class="section-head" style="padding:16px 16px 0"><h2>Captured Records Used by Metrics</h2></div>'+observedPointTable(x.points)+'</div>';
}
function observedPointTable(rows){
  if(!rows?.length)return'<div class="empty">No captured records for this grouping.</div>';
  return'<div class="table-wrap"><table><thead><tr><th>StorageRecordId</th><th>CapturedAt</th><th>Observed Unit Price</th><th>Observed Amount</th></tr></thead><tbody>'+
  rows.map(r=>'<tr><td>'+fmt(r.storageRecordId)+'</td><td>'+date(r.capturedAt)+'</td><td>'+fmt(r.unitPriceSilver)+'</td><td>'+fmt(r.amount)+'</td></tr>').join("")+
  '</tbody></table></div>';
}
function chartHtml(points){
  if(!points?.length)return'<div class="empty">No captured records for this grouping.</div>';
  const vals=points.map(p=>Number(p.unitPriceSilver)).filter(Number.isFinite);if(!vals.length)return'<div class="empty">No numeric observed unit prices.</div>';
  const min=Math.min(...vals),max=Math.max(...vals),range=max-min||1,w=900,h=200,pad=20;
  const pts=vals.map((v,i)=>{const x=pad+(i*Math.max(1,(w-pad*2)/(Math.max(vals.length-1,1))));const y=h-pad-((v-min)/range)*(h-pad*2);return [x,y,v]});
  return'<svg viewBox="0 0 '+w+' '+h+'" role="img" aria-label="Observed Unit Price Over Captured Records"><line x1="'+pad+'" y1="'+(h-pad)+'" x2="'+(w-pad)+'" y2="'+(h-pad)+'" stroke="#28303d"/><polyline fill="none" stroke="#8aa7ff" stroke-width="2" points="'+pts.map(p=>p[0]+','+p[1]).join(" ")+'"/>'+pts.map(p=>'<circle cx="'+p[0]+'" cy="'+p[1]+'" r="3" fill="#8aa7ff"><title>'+number(p[2])+'</title></circle>').join("")+'</svg>';
}
function responseLabel(v){return ({Offers:"Offers 응답",Requests:"Requests 응답",LoadoutOffers:"LoadoutOffers 응답"})[v]||v}
async function loadPriceSpreads(){
  try{
    const rows=await api("/api/price-spreads?limit=200");
    $("spreadList").innerHTML=rows.length?'<div class="panel table-wrap"><table><thead><tr><th>아이템 코드</th><th>품질/인챈트</th><th>응답 종류</th><th>최저 관측 도시</th><th>최저 단가</th><th>최고 관측 도시</th><th>최고 단가</th><th>가격 차이</th><th>차이율</th><th>도시 수</th><th>최근 수집</th></tr></thead><tbody>'+
      rows.map(x=>'<tr><td class="mono">'+esc(x.itemTypeId)+'</td><td>Q'+esc(x.qualityLevel)+' / E'+esc(x.enchantmentLevel)+'</td><td>'+esc(responseLabel(x.responseKind))+' · '+esc(x.auctionType)+'</td><td class="mono">'+esc(x.lowestPriceLocationId)+'</td><td>'+number(x.lowestObservedUnitPriceSilver)+' 실버</td><td class="mono">'+esc(x.highestPriceLocationId)+'</td><td>'+number(x.highestObservedUnitPriceSilver)+' 실버</td><td>'+number(x.observedSpreadSilver)+' 실버</td><td>'+(x.observedSpreadPercent==null?'—':Number(x.observedSpreadPercent).toFixed(1)+'%')+'</td><td>'+number(x.locationCount)+'</td><td>'+date(x.latestCapturedAt)+'</td></tr>').join('')+
      '</tbody></table></div><p class="muted" style="font-size:12px;margin-top:10px">최근 관측 응답의 가격 차이입니다. 실제 체결가나 순이익을 의미하지 않습니다.</p>':'<div class="panel empty">같은 아이템 조건의 데이터가 두 도시 이상에서 수집되어야 후보가 표시됩니다.</div>';
  }catch(e){$("spreadList").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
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
  const unknown=locationRows.filter(x=>x.locationId && !locationCanonical[String(x.locationId)]);
  const unknownHtml=unknown.length?'<span class="status-warn">미확인 ID '+unknown.map(x=>esc(x.locationId)+' ('+number(x.recordCount)+'건)').join(', ')+'</span>':"";
  const missing=locationRows.find(x=>!x.locationId);
  const missingHtml=missing?'<span class="status-warn">위치 정보 없음 <b>'+number(missing.recordCount)+'</b></span>':"";
  return known+extras+unknownHtml+missingHtml;
}
async function loadArbitrage(){
  const host=$("arbitrageList");
  try{
    const [rows,locationRows]=await Promise.all([api("/api/price-spreads?limit=500"),api("/api/location-summary")]);
    populateItemSuggestions(rows);
    const royalCities=new Set(["Bridgewatch","Martlock","Thetford","Fort Sterling","Lymhurst"]);
    const query=$("arbItem").value.trim();
    const cityQuery=$("arbCity").value.trim();
    const minPercent=Math.max(0,Number($("arbMinPercent").value)||0);
    const recognized=rows.filter(x=>locationCanonical[String(x.lowestPriceLocationId)]&&locationCanonical[String(x.highestPriceLocationId)]);
    const pairCandidates=rows.filter(x=>
      royalCities.has(locationKey(x.lowestPriceLocationId)) &&
      locationKey(x.highestPriceLocationId)==="Black Market"
    );
    const candidates=pairCandidates.filter(x=>{
      const matchesItem=itemMatches(x.itemTypeId,query);
      const matchesCity=cityMatches(x.lowestPriceLocationId,cityQuery);
      return matchesItem && matchesCity && x.observedSpreadPercent!=null && Number(x.observedSpreadPercent)>=minPercent;
    });
    $("arbitrageSummary").innerHTML=
      '<span>검색 후보 <b>'+number(candidates.length)+'</b>개</span>'+
      '<span>필터 적용 전 로얄→암시장 비교 <b>'+number(pairCandidates.length)+'</b>개</span>'+
      '<span>전체 가격 차이 데이터 <b>'+number(rows.length)+'</b>개</span>';
    $("arbitrageCoverage").innerHTML='<span>전체 DB 수집 현황 (관측 레코드 수)</span>'+locationCaptureGuide(locationRows);
    host.innerHTML=candidates.length?
      '<div class="panel table-wrap"><table><thead><tr><th>아이템</th><th>품질 / 인챈트</th><th>매수 후보 도시</th><th>로얄 관측 최저가</th><th>암시장 관측 최고가</th><th>관측 가격 차이</th><th>차이율</th><th>응답 / 주문 유형</th><th>최근 수집</th></tr></thead><tbody>'+
      candidates.map(x=>'<tr><td>'+itemCell(x.itemTypeId)+'</td><td>Q'+esc(x.qualityLevel)+' / E'+esc(x.enchantmentLevel)+'</td><td>'+esc(locationLabel(x.lowestPriceLocationId))+'</td><td>'+number(x.lowestObservedUnitPriceSilver)+' 실버</td><td>'+number(x.highestObservedUnitPriceSilver)+' 실버</td><td><strong>'+number(x.observedSpreadSilver)+' 실버</strong></td><td><strong>'+Number(x.observedSpreadPercent).toFixed(1)+'%</strong></td><td>'+esc(responseLabel(x.responseKind))+' · '+esc(x.auctionType)+'</td><td>'+date(x.latestCapturedAt)+'</td></tr>').join("")+
      '</tbody></table></div><p class="help-note">표의 도시명은 수집된 Location ID를 기준으로 변환했습니다. 알 수 없는 ID는 분석 대상에서 제외하지 않고 원시 데이터에서 확인할 수 있도록 보존합니다. 가격 차이는 체결 가능한 순이익을 뜻하지 않습니다.</p>':
      '<div class="panel empty"><strong style="color:var(--text)">조건에 맞는 차익 후보가 없습니다.</strong><div class="help-note">다음 순서로 확인하세요.<br>1. 로얄 도시 시장과 칼레온 암시장을 각각 열어 데이터를 수집했는지 확인합니다.<br>2. 위 수집 도시 범위에서 암시장과 최소 한 곳 이상의 로얄 도시가 표시되는지 확인합니다.<br>3. 아이템 검색어를 지우고 최소 차이율을 0%로 낮춰 다시 검색합니다.<br>4. 도시가 표시되는데도 후보가 없다면 같은 아이템·품질·인챈트·응답 종류·주문 유형 데이터가 양쪽에 있는지 확인합니다.<br><br>현재 데이터 중 Location ID를 인식하지 못한 경우 원시 데이터에서 해당 ID를 확인해야 합니다.</div></div>';
  }catch(e){host.innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>';$("arbitrageCoverage").innerHTML=""}
}
function clearArbitrage(){
  $("arbItem").value="";
  $("arbCity").value="";
  $("arbMinPercent").value="0";
  loadArbitrage();
}
async function loadData(offset){
  const p=new URLSearchParams();
  [["itemTypeId","fItem"],["locationId","fLocation"],["qualityLevel","fQuality"],["enchantmentLevel","fEnchant"],["responseKind","fResponse"],["observationId","fObservation"]].forEach(([q,id])=>{if($(id).value.trim())p.set(q,$(id).value.trim())});
  if($("fFrom").value)p.set("from",new Date($("fFrom").value).toISOString());
  if($("fTo").value)p.set("to",new Date($("fTo").value).toISOString());
  p.set("limit","100");p.set("offset",offset);
  try{
    const rows=await api("/api/records?"+p);
    $("dataSummary").innerHTML='<span>현재 페이지 <b>'+number(rows.length)+'</b>건</span><span>표시 범위 <b>'+number(rows.length?offset+1:0)+'–'+number(offset+rows.length)+'</b></span><span>페이지당 <b>100</b>건</span>';
    $("dataList").innerHTML=rows.length?'<div class="panel">'+recordTable(rows)+'</div><div class="pagination"><button class="action" '+(offset===0?'disabled':'')+' onclick="loadData('+Math.max(0,offset-100)+')">이전</button><button class="action" '+(rows.length<100?'disabled':'')+' onclick="loadData('+(offset+100)+')">다음</button></div>':'<div class="panel empty">조건에 맞는 데이터가 없습니다. 필터를 확인하거나 초기화하세요.</div>';
  }catch(e){$("dataSummary").innerHTML='';$("dataList").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function clearFilters(){["fItem","fLocation","fQuality","fEnchant","fResponse","fObservation","fFrom","fTo"].forEach(id=>$(id).value="");loadData(0)}
loadOverview();
