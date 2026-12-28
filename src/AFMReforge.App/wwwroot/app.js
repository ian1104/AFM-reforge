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
  if(page==="overview")loadOverview(); if(page==="observations")loadObservations(); if(page==="groups")loadGroups(); if(page==="spreads")loadPriceSpreads(); if(page==="data")loadData(0); if(page==="diagnostics")loadDiagnostics();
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
function recordTable(rows){
  if(!rows?.length)return'<div class="empty">No records in this observation.</div>';
  return'<div class="table-wrap"><table><thead><tr><th>StorageRecordId</th><th>OrderId</th><th>Item</th><th>Item Group</th><th>Location</th><th>Q</th><th>E</th><th>UnitPriceSilver</th><th>Amount</th><th>AuctionType</th><th>Expires</th><th>DistanceFee</th><th>CapturedAt</th></tr></thead><tbody>'+
  rows.map(r=>'<tr><td>'+fmt(r.storageRecordId)+'</td><td class="mono">'+fmt(r.orderId)+'</td><td>'+fmt(r.itemTypeId)+'</td><td>'+fmt(r.itemGroupTypeId)+'</td><td>'+fmt(r.locationId)+'</td><td>'+fmt(r.qualityLevel)+'</td><td>'+fmt(r.enchantmentLevel)+'</td><td>'+fmt(r.unitPriceSilver)+'</td><td>'+fmt(r.amount)+'</td><td>'+fmt(r.auctionType)+'</td><td>'+fmt(r.expires)+'</td><td>'+fmt(r.distanceFee)+'</td><td>'+date(r.capturedAt)+'</td></tr>').join("")+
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
async function loadData(offset){
  const p=new URLSearchParams();
  [["itemTypeId","fItem"],["locationId","fLocation"],["qualityLevel","fQuality"],["enchantmentLevel","fEnchant"],["responseKind","fResponse"],["observationId","fObservation"]].forEach(([q,id])=>{if($(id).value)p.set(q,$(id).value)});
  if($("fFrom").value)p.set("from",new Date($("fFrom").value).toISOString());
  if($("fTo").value)p.set("to",new Date($("fTo").value).toISOString());
  p.set("limit","100");p.set("offset",offset);
  try{const rows=await api("/api/records?"+p);$("dataList").innerHTML=rows.length?'<div class="panel">'+recordTable(rows)+'</div><div class="pagination"><button class="action" onclick="loadData('+(Math.max(0,offset-100))+')">Previous</button><button class="action" onclick="loadData('+(offset+100)+')">Next</button></div>':'<div class="panel empty">No records match the current filters.</div>'}catch(e){$("dataList").innerHTML='<div class="panel empty error">'+esc(e.message)+'</div>'}
}
function clearFilters(){["fItem","fLocation","fQuality","fEnchant","fResponse","fObservation","fFrom","fTo"].forEach(id=>$(id).value="");loadData(0)}
loadOverview();
