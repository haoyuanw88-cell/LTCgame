package analytics

const feedbackHTML = `
<section class="view" id="feedbackPage" hidden>
  <article class="panel">
    <div class="panel-head">
      <div><h2>玩家意見</h2><div class="muted">依送出時間由新到舊排列</div></div>
      <button class="secondary-btn" id="feedbackReload" type="button">重新載入</button>
    </div>
    <div class="muted" id="feedbackStatus" role="status"></div>
    <div class="task-list" id="feedbackList"></div>
    <div class="actions" id="feedbackPager" hidden style="margin-top:14px">
      <button class="secondary-btn" id="feedbackPrevious" type="button">上一頁</button>
      <button class="secondary-btn" id="feedbackNext" type="button">下一頁</button>
    </div>
  </article>
</section>
`

const feedbackJS = `
let feedbackCursors=[0];
let feedbackNextBefore=0;
let feedbackLoading=false;
const feedbackDate=new Intl.DateTimeFormat('zh-TW',{
  timeZone:'Asia/Taipei',dateStyle:'medium',timeStyle:'short'
});

function renderFeedback(items){
  const list=byId('feedbackList');
  list.replaceChildren();
  for(const item of items){
    const card=document.createElement('article');
    card.className='task';
    card.style.display='block';
    const date=document.createElement('div');
    date.className='task-meta';
    date.textContent=feedbackDate.format(new Date(item.submittedAt));
    const message=document.createElement('p');
    message.style.cssText='white-space:pre-wrap;overflow-wrap:anywhere;margin:6px 0 0';
    message.textContent=item.message;
    card.append(date,message);
    list.append(card);
  }
}

async function loadFeedback(cursors=[0]){
  if(!currentPermissions?.manageUsers||feedbackLoading)return;
  feedbackLoading=true;
  byId('feedbackReload').disabled=true;
  byId('feedbackPager').hidden=true;
  byId('feedbackList').replaceChildren();
  setText('feedbackStatus','正在載入玩家意見…');
  try{
    const before=cursors[cursors.length-1];
    const url='/api/v1/admin/feedback'+(before?'?before='+before:'');
    const response=await fetch(url,{cache:'no-store',credentials:'same-origin'});
    if(!response.ok)throw new Error(await readAPIError(response,'暫時無法載入玩家意見。'));
    const data=await response.json();
    renderFeedback(data.items);
    feedbackCursors=cursors;
    feedbackNextBefore=data.nextBefore;
    setText('feedbackStatus',data.items.length?'':'目前沒有玩家意見。');
    byId('feedbackPrevious').disabled=cursors.length===1;
    byId('feedbackNext').disabled=!feedbackNextBefore;
    byId('feedbackPager').hidden=cursors.length===1&&!feedbackNextBefore;
  }catch(error){
    setText('feedbackStatus',error.message||'暫時無法載入玩家意見。');
  }finally{
    feedbackLoading=false;
    byId('feedbackReload').disabled=false;
  }
}

byId('feedbackReload').addEventListener('click',()=>loadFeedback());
byId('feedbackPrevious').addEventListener('click',()=>loadFeedback(feedbackCursors.slice(0,-1)));
byId('feedbackNext').addEventListener('click',()=>loadFeedback([...feedbackCursors,feedbackNextBefore]));
`
