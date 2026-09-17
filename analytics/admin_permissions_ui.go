package analytics

const permissionsJS = `
let currentPermissions=null;
function updateRoleHint(){const role=byId('adminRole').value;byId('adminInstitution').required=role==='institution_staff';const hints={admin:'系統管理員擁有全部權限，可管理帳號、角色、機構、歸屬並查看稽核。',operator:'營運管理員擁有全部權限，可管理帳號、角色、機構、歸屬並查看稽核。',viewer:'檢視者可查看全部機構的統計與玩家資料，不能修改資料。',institution_staff:'機構人員只能查看所屬機構的統計與個案，必須指定啟用中的機構。'};setText('adminRoleHint',hints[role]||'')}
async function initAdminConsole(){try{const response=await fetch('/api/v1/admin/me',{cache:'no-store',credentials:'same-origin'});if(!response.ok)throw new Error(await readAPIError(response,'登入權限已變更，請重新登入'));currentPermissions=await response.json();for(const el of document.querySelectorAll('[data-permission]'))el.hidden=el.dataset.permission==='users'?!currentPermissions.manageUsers:!currentPermissions.manageInstitutions;byId('staffMembershipOption').hidden=!currentPermissions.manageUsers;byId('staffMembershipOption').disabled=!currentPermissions.manageUsers;updateRoleHint();await loadInstitutions();refresh()}catch(e){currentPermissions=null;showPlayerMessage('無法載入後台權限',e.message,'risk')}}
byId('adminRole').addEventListener('change',updateRoleHint);
byId('adminUsersBody').addEventListener('click',e=>{const button=e.target.closest('[data-edit-admin]');if(!button)return;const user=state.access?.adminUsers.find(u=>String(u.id)===button.dataset.editAdmin);if(!user)return;byId('adminGoogleEmail').value=user.googleEmail;byId('adminDisplayName').value=user.displayName;byId('adminRole').value=user.role;byId('adminInstitution').value=String(user.institutionId||0);updateRoleHint();byId('adminUserForm').scrollIntoView({behavior:'smooth',block:'center'});showAccessMessage('編輯 '+user.googleEmail+'：修改後按儲存使用者。','')});
`
