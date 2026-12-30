# Creates one disposable guest and two retained synthetic scores on Encore staging.
# No personal accounts or saved credentials are used.
param([Parameter(Mandatory)][switch]$CreateTestData)
if(!$CreateTestData){throw 'Explicit -CreateTestData required'}
$ErrorActionPreference='Stop'
$root='https://staging-hello-8shi.encr.app'
function Invoke-RadarApi($path,$account,$payload){
 $opts=@{Uri="$root/api/$path";TimeoutSec=20;MaximumRedirection=0}
 if($account){$opts.Headers=@{Authorization="Bearer "+$account.accessToken}}
 if($null -ne $payload){$opts.Method='Post';$opts.ContentType='application/json';$opts.Body=ConvertTo-Json $payload -Depth 8 -Compress}
 Invoke-RestMethod @opts
}
$guest=@{installationUid=[guid]::NewGuid().ToString('N');displayName='QA Radar Sync'}
$a=$null;$b=$null
try{
$a=Invoke-RadarApi 'v2/auth/guest' $null $guest
$b=Invoke-RadarApi 'v2/auth/guest' $null $guest
if(!$a.isNewPlayer -or !$a.accessToken -or !$b.accessToken -or $a.playerId -ne $b.playerId -or $a.accessToken -eq $b.accessToken){throw 'session check failed'}
'Two independent sessions confirmed'
$path='v1/player/game-history?game=stroop_color_match&page=0'
function Submit-RadarScore($account,$score){
 $start=Invoke-RadarApi 'v1/assessments/start' $account @{gameCode='STP'}
 $now=[datetime]::UtcNow
 $body=@{sessionId=$start.sessionId;sessionToken=$start.sessionToken;gameCode='STP';taskVersion='4.0.0';mode='test';startedAtUtc=$now.AddSeconds(-60).ToString('o');endedAtUtc=$now.ToString('o');completionStatus='completed';trials=@();metrics=@(@{metricCode='TPI';domainCode='ATT';value=$score;qualityFlag='valid';calculationVersion='4.0.0'})}
 $result=Invoke-RadarApi 'v1/assessments' $account $body
 if(!$result.stored -or !$result.created -or $result.metricCount -ne 1){throw 'upload failed'}
 $retry=Invoke-RadarApi 'v1/assessments' $account $body
 if($retry.created -or !$retry.stored){throw 'duplicate upload failed'}
 return $result.sessionId
}
$id1=Submit-RadarScore $a 69
'A uploaded 69, retry deduplicated'
for($i=0;$i -lt 36;$i++){
 $first=Invoke-RadarApi $path $b
 if($first.Rows[0].SessionId){break}
 Start-Sleep -Seconds 5
}
if($first.Rows.Count -ne 1 -or $first.Rows[0].SessionId -ne $id1 -or $first.Rows[0].Score -ne 69 -or !$first.Rows[0].EndedAtUtc){throw 'B did not receive new API fields'}
'B read 69 with session ID and timestamp'
$id2=Submit-RadarScore $b 91
$left=Invoke-RadarApi $path $a
$right=Invoke-RadarApi $path $b
foreach($page in @($left,$right)){
 if($page.Rows.Count -ne 2 -or $page.Rows[0].SessionId -ne $id2 -or $page.Rows[1].SessionId -ne $id1 -or $page.Rows[0].Score -ne 91 -or $page.Rows[1].Score -ne 69){throw 'history mismatch'}
}
$left.Rows | Select-Object SessionId,EndedAtUtc,Score,Valid
'Both histories match. Average: '+($left.Rows|Measure-Object Score -Average).Average
foreach($game in 'number_order','number_sum','card_memory_battle','pipe_connection','supermarket_shopping','true_false_life_quiz','gopher_reaction'){
 $empty=Invoke-RadarApi "v1/player/game-history?game=$game&page=0" $b
 if($null -eq $empty.Rows -or $empty.Rows.Count){throw "unexpected history $game"}
}
'All 8 queries succeeded'
}finally{
 foreach($account in @($a,$b)){if($account.accessToken){$null=Invoke-RadarApi 'v2/auth/logout' $account @{};'Logged out'}}
}
