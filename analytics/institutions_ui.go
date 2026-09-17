package analytics

const institutionHTML = `
<section class="view" id="institutionPage" hidden>
 <article class="panel">
  <div class="panel-head"><div><h2>機構管理</h2><div class="muted">管理機構基本資料與個案、人員歸屬</div></div><button type="button" class="primary-btn" id="newInstitution">新增機構</button></div>
  <div class="actions"><input class="control" id="institutionSearch" placeholder="搜尋機構名稱／代碼" aria-label="搜尋機構"><select class="control" id="institutionStatus" aria-label="機構狀態"><option value="">全部狀態</option><option value="active">啟用</option><option value="inactive">停用</option></select></div>
  <p id="institutionMessage" role="status" aria-live="polite"></p>
  <div style="overflow:auto"><table><thead><tr><th>機構名稱／代碼</th><th>聯絡人</th><th>地址</th><th>個案人數</th><th>工作人員人數</th><th>狀態</th><th>操作</th></tr></thead><tbody id="institutionsBody"></tbody></table></div>
 </article>
 <article class="panel" id="institutionEditor" style="margin-top:16px" hidden>
  <h2 id="institutionEditorTitle">新增機構</h2>
  <form id="institutionForm" class="grid" style="margin-top:16px">
   <input id="institutionEditID" type="hidden">
   <label>機構名稱（必填）<input class="control" style="width:100%" name="name" maxlength="120" required></label>
   <label>機構代碼（必填）<input class="control" style="width:100%" name="code" maxlength="32" pattern="[A-Za-z0-9_-]+" title="英文字母、數字、連字號與底線" required></label>
   <label>地址<input class="control" style="width:100%" name="address" maxlength="300"></label>
   <label>聯絡人<input class="control" style="width:100%" name="contactName" maxlength="80"></label>
   <label>備註<textarea class="control" style="width:100%;font:inherit;resize:vertical" name="notes" maxlength="2000" rows="3"></textarea></label>
   <label>狀態<select class="control" name="active"><option value="true">啟用</option><option value="false">停用</option></select></label>
   <div class="actions"><button type="submit" class="primary-btn" id="saveInstitution">儲存機構</button><button type="button" class="secondary-btn" id="cancelInstitution">取消</button></div>
  </form>
 </article>
 <article class="panel" style="margin-top:16px">
  <div class="panel-head"><div><h2>個案與人員歸屬</h2><div class="muted">每位個案、人員可歸屬一個機構；選擇未分配可解除歸屬。</div></div></div>
  <div class="actions"><select class="control" id="memberKind" aria-label="成員類型"><option value="player">個案</option><option value="staff" id="staffMembershipOption" hidden>工作人員</option></select><input class="control" id="memberSearch" placeholder="搜尋個案 ID／人員" aria-label="搜尋成員"><span class="muted">依上方機構篩選顯示</span></div>
  <div style="overflow:auto"><table><thead><tr><th>個案／人員</th><th>角色</th><th>所屬機構</th><th>操作</th></tr></thead><tbody id="membersBody"></tbody></table></div>
  <div class="actions" style="margin-top:12px"><button class="secondary-btn" id="memberPrev" type="button">上一頁</button><span id="memberPageLabel"></span><button class="secondary-btn" id="memberNext" type="button">下一頁</button></div>
 </article>
</section>`

const institutionJS = `
let institutionData={institutions:[],players:[],staff:[]}, memberPage=0, scopeVersion=0, refreshVersion=0;
function scopedURL(path){return path+(path.includes('?')?'&':'?')+'institutionId='+encodeURIComponent(byId('institutionFilter').value)}
function institutionMessage(text,error=false){const box=byId('institutionMessage');box.textContent=text;box.style.color=error?'var(--red)':'var(--primary)'}
function institutionOptions(selected,filter=false){return (filter&&currentPermissions?.role==='institution_staff'?'':filter?'<option value="">全部機構</option><option value="unassigned">未分配</option>':'<option value="0">未分配</option>')+institutionData.institutions.map(i=>'<option value="'+i.id+'" '+(String(i.id)===String(selected)?'selected ':'')+(!filter&&!i.active&&String(i.id)!==String(selected)?'disabled':'')+'>'+esc(i.name)+' · '+esc(i.code)+(i.active?'':'（停用）')+'</option>').join('')}
async function institutionRequest(url,body){const r=await fetch(url,{method:body?'POST':'GET',credentials:'same-origin',cache:'no-store',headers:body?{'Content-Type':'application/json'}:{},body:body?JSON.stringify(body):undefined});if(!r.ok)throw new Error(await readAPIError(r,'操作失敗，請稍後再試'));return r.json()}
async function loadInstitutions(){try{institutionData=await institutionRequest('/api/v1/admin/institutions');const filter=byId('institutionFilter');const previous=filter.value;filter.innerHTML=institutionOptions(previous,true);filter.value=currentPermissions?.role==='institution_staff'?String(currentPermissions.institutionId):previous;filter.disabled=currentPermissions?.role==='institution_staff';const picker=byId('adminInstitution'),chosen=picker.value;picker.innerHTML=institutionOptions(chosen);picker.value=chosen;renderInstitutions();renderMembers()}catch(e){institutionMessage(e.message,true)}}
function renderInstitutions(){const q=byId('institutionSearch').value.trim().toLowerCase(),status=byId('institutionStatus').value;const rows=institutionData.institutions.filter(i=>(i.name+' '+i.code).toLowerCase().includes(q)&&(!status||i.active===(status==='active')));byId('institutionsBody').innerHTML=rows.map(i=>'<tr><td><strong>'+esc(i.name)+'</strong><div class="muted">'+esc(i.code)+'</div></td><td>'+esc(i.contactName||'—')+'</td><td>'+esc(i.address||'—')+'</td><td>'+i.playerCount+'</td><td>'+i.staffCount+'</td><td><span class="pill '+(i.active?'':'warn')+'">'+(i.active?'啟用':'停用')+'</span></td><td><button class="secondary-btn" data-edit-institution="'+i.id+'">查看／編輯</button> <button class="secondary-btn" data-filter-institution="'+i.id+'">管理歸屬</button></td></tr>').join('')||'<tr><td colspan="7" class="muted">沒有符合條件的機構，請新增機構。</td></tr>'}
function editInstitution(id){const i=institutionData.institutions.find(i=>i.id===Number(id));byId('institutionEditor').hidden=false;byId('institutionEditID').value=i?.id||'';setText('institutionEditorTitle',i?'編輯機構':'新增機構');const form=byId('institutionForm');form.reset();for(const field of ['name','code','address','contactName','notes'])form.elements[field].value=i?.[field]||'';form.elements.active.value=String(i?i.active:true);byId('institutionEditor').scrollIntoView({behavior:'smooth',block:'start'});form.elements.name.focus()}
function renderMembers(){const kind=byId('memberKind').value,scope=byId('institutionFilter').value,q=byId('memberSearch').value.trim().toLowerCase();const members=(kind==='player'?institutionData.players:institutionData.staff).filter(m=>(!scope||(scope==='unassigned'?m.institutionId===0:String(m.institutionId)===scope))&&(m.id+' '+m.label).toLowerCase().includes(q));const pages=Math.max(1,Math.ceil(members.length/20));memberPage=Math.max(0,Math.min(memberPage,pages-1));byId('membersBody').innerHTML=members.slice(memberPage*20,memberPage*20+20).map(m=>'<tr><td>'+esc(m.label)+'</td><td>'+esc(m.role||'個案')+'</td><td><select class="control" aria-label="'+esc(m.label)+' 所屬機構" data-member-select="'+esc(m.id)+'">'+institutionOptions(m.institutionId)+'</select></td><td><button class="secondary-btn" data-assign-member="'+esc(m.id)+'">儲存歸屬</button></td></tr>').join('')||'<tr><td colspan="4" class="muted">目前範圍沒有成員。可切換全部機構或未分配；新工作人員請先至權限與稽核新增。</td></tr>';setText('memberPageLabel',(memberPage+1)+' / '+pages+' · '+members.length+' 位');byId('memberPrev').disabled=memberPage===0;byId('memberNext').disabled=memberPage===pages-1}
function changeInstitutionScope(){scopeVersion++;resetComparisonScope();state.playerIDs=[];state.playerIDsLoaded=false;state.playerIDsLoading=false;state.playerPage=0;byId('playerResult').hidden=true;byId('playerIdInput').value='';closePlayerPicker();renderPlayerPicker();renderAll({});memberPage=0;renderMembers();refresh()}
byId('institutionFilter').addEventListener('change',changeInstitutionScope);
byId('institutionSearch').addEventListener('input',renderInstitutions);byId('institutionStatus').addEventListener('change',renderInstitutions);
byId('newInstitution').addEventListener('click',()=>editInstitution(0));byId('cancelInstitution').addEventListener('click',()=>byId('institutionEditor').hidden=true);
byId('institutionsBody').addEventListener('click',e=>{const edit=e.target.closest('[data-edit-institution]'),filter=e.target.closest('[data-filter-institution]');if(edit)editInstitution(edit.dataset.editInstitution);if(filter){byId('institutionFilter').value=filter.dataset.filterInstitution;changeInstitutionScope();byId('memberKind').focus()}});
byId('institutionForm').addEventListener('submit',async e=>{e.preventDefault();const button=byId('saveInstitution');button.disabled=true;const f=e.target.elements;try{await institutionRequest('/api/v1/admin/institutions',{id:Number(byId('institutionEditID').value)||0,name:f.name.value,code:f.code.value,address:f.address.value,contactName:f.contactName.value,notes:f.notes.value,active:f.active.value==='true'});byId('institutionEditor').hidden=true;institutionMessage('機構已儲存。');await loadInstitutions();loadAdminAccess()}catch(e){institutionMessage(e.message,true)}finally{button.disabled=false}});
byId('memberKind').addEventListener('change',()=>{memberPage=0;renderMembers()});byId('memberSearch').addEventListener('input',()=>{memberPage=0;renderMembers()});byId('memberPrev').addEventListener('click',()=>{memberPage--;renderMembers()});byId('memberNext').addEventListener('click',()=>{memberPage++;renderMembers()});
byId('membersBody').addEventListener('click',async e=>{const button=e.target.closest('[data-assign-member]');if(!button)return;button.disabled=true;const select=button.closest('tr').querySelector('select');try{await institutionRequest('/api/v1/admin/institution-membership',{kind:byId('memberKind').value,memberId:button.dataset.assignMember,institutionId:Number(select.value)});institutionMessage('歸屬已儲存。');await loadInstitutions();changeInstitutionScope()}catch(e){institutionMessage(e.message,true)}finally{button.disabled=false}});
`
