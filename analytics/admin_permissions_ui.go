package analytics

const permissionsJS = `
let currentPermissions=null;
function updateRoleHint(){byId('adminInstitution').required=byId('adminRole').value==='institution_staff'}
async function initAdminConsole(){try{const response=await fetch('/api/v1/admin/me',{cache:'no-store',credentials:'same-origin'});if(!response.ok)throw new Error(await readAPIError(response,'登入權限已變更，請重新登入'));currentPermissions=await response.json();for(const el of document.querySelectorAll('[data-permission]'))el.hidden=!({users:currentPermissions.manageUsers,roles:currentPermissions.manageRoles,institutions:currentPermissions.manageInstitutions,players:currentPermissions.queryPlayers}[el.dataset.permission]);byId('staffMembershipOption').hidden=!currentPermissions.manageUsers;byId('staffMembershipOption').disabled=!currentPermissions.manageUsers;updateRoleHint();await loadInstitutions();refresh()}catch(e){currentPermissions=null;showPlayerMessage('無法載入後台權限',e.message,'risk')}}
byId('adminRole').addEventListener('change',updateRoleHint);
byId('adminUsersBody').addEventListener('click',e=>{const button=e.target.closest('[data-edit-admin]');if(!button)return;const user=state.access?.adminUsers.find(u=>String(u.id)===button.dataset.editAdmin);if(!user)return;byId('adminGoogleEmail').value=user.googleEmail;byId('adminDisplayName').value=user.displayName;byId('adminRole').value=user.role;byId('adminInstitution').value=String(user.institutionId||0);updateRoleHint();byId('adminUserForm').scrollIntoView({behavior:'smooth',block:'center'});showAccessMessage('編輯 '+user.googleEmail+'：修改後按儲存使用者。','')});
`
