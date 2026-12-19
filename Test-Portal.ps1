param([switch]$Browser)
$env:NoticeContact='portal@example.invalid'
$env:PortalDemo='false'
$env:PayrollMail__Enabled='false'
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$root = Join-Path $env:LOCALAPPDATA 'AI-Coding'
$psql = "$env:ProgramFiles\PostgreSQL\17\bin\psql.exe"
$env:PGPASSFILE = "$root\pgpass.conf"
$env:PGCLIENTENCODING = 'UTF8'
$target = 'portal_integration'
$conn = @('-X','-w','-h','127.0.0.1','-p','55432','-U','portal_owner','-v','ON_ERROR_STOP=1')
function Invoke-TestSql([string]$sql) {
    $out = & $psql @conn -d $target -At -c $sql
    if ($LASTEXITCODE -ne 0) { throw "SQL failed" }
    return $out
}
$exists = & $psql @conn -d postgres -At -c "SELECT 1 FROM pg_database WHERE datname='portal_integration'"
if ($LASTEXITCODE -ne 0) { throw 'Cannot check local database' }
if (!$exists) {
    & $psql @conn -d postgres -c 'CREATE DATABASE portal_integration'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create test database' }
}
$env:PGOPTIONS='-c client_min_messages=warning'
$appPassword=(Get-Content "$root\runtime.conf" -Raw).Trim().Split(':')[-1]
& $psql @conn -d $target -1 -q -f Database/schema.sql -f Database/seed.sql -f Database/runtime.sql
if ($LASTEXITCODE -ne 0) {throw 'Test schema failed'}
& $psql @conn -d $target -q -f Database/test-payroll.sql
if ($LASTEXITCODE -ne 0) {throw 'Payroll checks failed'}
$env:ConnectionStrings__Portal="Host=127.0.0.1;Port=55432;Database=$target;Username=portal_app;Password=$appPassword"
$env:ConnectionStrings__Provision="Host=127.0.0.1;Port=55432;Database=$target;Username=portal_owner;Passfile=$env:PGPASSFILE"
$appPassword=$null
Invoke-TestSql @"
INSERT INTO directory_history(kind,code,name,extra,profile,editor)
SELECT 'employees',code,name,department,jsonb_build_object('email','contact@example.invalid'),'E01'
FROM employees WHERE code='E01' AND NOT EXISTS(SELECT FROM directory_history WHERE kind='employees' AND code='E01');
"@
$password=[guid]::NewGuid().ToString()
function Set-TestUser($login,$employee,$role) {
    @($password,$password) | & Back/bin/Debug/net10.0/Portal.exe provision $login $employee $role
    if ($LASTEXITCODE -ne 0) {throw 'Test account failed'}
}
Set-TestUser demo01 E01 admin
Set-TestUser demo02 E02 staff
$ErrorActionPreference='Stop'
$env:ASPNETCORE_WEBROOT=Join-Path $PSScriptRoot 'Front/dist/company-portal/browser'
$env:LaunchPortal='false'
$base='http://127.0.0.1:15184'
$api=Start-Process Back/bin/Debug/net10.0/Portal.exe -ArgumentList '--urls',$base -WindowStyle Hidden -PassThru
try {
    for ($i=0; $i -lt 25; $i++) {
        if ($api.HasExited) {throw "API failed to start"}
        try { $menus=Invoke-RestMethod "$base/api/modules" -TimeoutSec 3; break } catch { Start-Sleep -Milliseconds 400 }
    }
    if ($menus.Count -ne 8 -or $menus[0].id -ne 1) { throw 'Unexpected module list' }
    Write-Host "Database modules: $($menus.Count)"

    $client = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    function Test-Api($method,$path,$status,$data=$null) {
        $request = @{
            Method=$method; Uri="$base/api/$path"; WebSession=$client
            Headers=@{'X-Portal-Request'='1'}; SkipHttpErrorCheck=$true; TimeoutSec=10
        }
        if ($null -ne $data) {
            $request.ContentType='application/json; charset=utf-8'
            $request.Body=($data | ConvertTo-Json -Depth 8)
        }
        $response=Invoke-WebRequest @request
        if ($response.StatusCode -ne $status) {throw "$method $path expected $status received $($response.StatusCode): $($response.Content)"}
        Write-Host "$method $path $status"
        if ($response.StatusCode -lt 400 -and $response.Content) {return ($response.Content | ConvertFrom-Json)}
    }
    $headersCheck=Invoke-WebRequest "$base/api/logout" -Method Post -SkipHttpErrorCheck
    if ("$($headersCheck.Headers['Referrer-Policy'])" -ne 'no-referrer' -or
        "$($headersCheck.Headers['Permissions-Policy'])" -notmatch 'camera=\(\)' -or
        "$($headersCheck.Headers['Cache-Control'])" -notmatch 'no-store') {throw 'Missing privacy headers'}
    if ($headersCheck.StatusCode -ne 403) {throw 'Missing request header accepted'}
    Test-Api POST login 400 @{}
    Test-Api POST login 401 @{login='demo01'; password='bad'}
    $user=Test-Api POST login 200 @{login='demo01'; password=$password}
    if ($user.remainingMs -lt 3590000 -or $user.remainingMs -gt 3600000) {throw 'Unexpected session duration'}
    if (!$user.admin -or (Test-Api GET session 200).employee -ne 'E01') {throw 'Session failed'}
    $accounts=Test-Api GET accounts 200
    if ($accounts[0].PSObject.Properties.Name -contains 'password_hash') {throw 'Exposed hash'}
    Test-Api PUT accounts/demo01/enabled 400 @{enabled=$false}
    Test-Api PUT accounts/demo02/enabled 204 @{enabled=$false}
    Test-Api PUT accounts/demo02/enabled 204 @{enabled=$true}
    Test-Api POST accounts 400 @{login='x';password='short'}
    Test-Api POST accounts 409 @{login='demo01';employee='E01';password=$password}
    Test-Api PUT password 400 @{current=$password;password=$password}
    $uid=[guid]::NewGuid().ToString('N').Substring(0,10)
    Test-Api GET directory/bogus 404
    Test-Api GET directory/partners?page=0 400
    Test-Api GET 'directory/employees?sort=invalid' 400
    Test-Api GET 'directory/partners?size=15' 400
    $null=Test-Api GET 'directory/employees?size=0&sort=position&desc=true' 200
    $null=Test-Api GET 'orders?kind=purchase&size=20' 200
    $null=Test-Api GET 'inventory?size=50' 200
    Test-Api DELETE 'records/accounts/demo01' 409
    Test-Api POST directory/partners 400 @{code='bad code';name=' '}
    Test-Api POST directory/employees 400 @{code=$uid;name='Test';extra='missing'}
    foreach ($kind in 'partners','departments','employees','items','warehouses') {
        $extra=if ($kind -eq 'employees') {'D01'} else {'kg'}
        $entry=@{code=$uid;name="O'Brien-$uid";extra=$extra}
        if ($kind -eq 'employees') {
            $entry.profile=@{position='Unknown title'}
            Test-Api POST directory/employees 400 $entry
            $entry.profile.position='Systems Engineer'
        }
        if ($kind -eq 'partners') {
            $entry.profile=@{email='invalid';type='both'}
            Test-Api POST directory/partners 400 $entry
            $entry.profile.email="example-$uid@example.org"
        }
        $created=Test-Api POST "directory/$kind" 201 $entry
        Test-Api POST "directory/$kind" 409 $entry
        $row=Test-Api GET "directory/${kind}?q=$uid" 200
        if ($row.name -ne $entry.name -or !$row.version) {throw 'Directory mismatch'}
        if ($kind -eq 'employees') {
            Test-Api POST directory/employees 400 @{code='E02';name='Test';extra='D01';profile=$entry.profile;version=$row.version}
        }
        $entry.version=$row.version
        $entry.name="Updated-$uid"
        Test-Api POST "directory/$kind" 204 $entry
        Test-Api POST "directory/$kind" 409 $entry
    }
    $revisions=Test-Api GET "directory/partners/$uid/history" 200
    if ($revisions.Count -ne 2 -or $revisions[0].profile.email -ne "example-$uid@example.org") {throw 'Profile history mismatch'}
    $created=Test-Api POST accounts 201 @{login=$uid;employee=$uid;password=$password}
    Test-Api GET 'orders?kind=bad' 400
    Test-Api GET 'orders?kind=sale&from=2026-01-02&to=2026-01-01' 400
    Test-Api POST orders 400 @{}
    $order=@{code=$uid;partner='P01';kind='sale';date='2026-12-01';lines=@(
        @{item='I01';quantity=1.25;unitPrice=10},
        @{item='invalid';quantity=2;unitPrice=2.25}
    )}
    Test-Api POST orders 400 $order
    if ((Invoke-TestSql "SELECT count(*) FROM orders WHERE code='$uid'") -ne 0) {throw 'Partial order persisted'}
    $order.lines[1].item='I02'
    $order.lines[1].quantity=0.0001
    Test-Api POST orders 400 $order
    $order.lines[1].quantity=2
    $created=Test-Api POST orders 201 $order
    Test-Api POST orders 409 $order
    $result=Test-Api GET "orders?kind=sale&q=$uid" 200
    if ($result.amount -ne 17 -or $result.lines -ne 2) {throw 'Order total mismatch'}
    $details=Test-Api GET "orders/$uid" 200
    if ($details[1].price -ne 2.25) {throw 'Price mismatch'}
    $order.kind='purchase'
    $order.code='B'+$uid
    $created=Test-Api POST orders 201 $order
    $empty=Test-Api GET "orders?kind=purchase&partner=P02&q=$uid" 200
    if ($empty) {throw 'Partner filter leaked orders'}
    $purchase=Test-Api GET "orders?kind=purchase&q=$uid" 200
    if ($purchase.code -ne $order.code) {throw 'Purchase not found'}
    $job=@{code=$uid;product='I01';quantity=1.25;due='2026-12-03';order=$uid;line=1}
    $created=Test-Api POST production 201 $job
    $job.code='J'+$uid
    Test-Api POST production 409 $job
    $open=Test-Api GET "production?status=open&q=$uid" 200
    if ($open.code -ne $uid) {throw 'Missing job'}
    $move=@{id=[guid]::NewGuid();warehouse=$uid;item='I01';delta=1.25;reason='Job completed';job=$uid}
    $check=@{heat='H'+$uid;verdict='hold';note='Check dimensions';previous=0}
    $path="production/$uid/inspections"
    Test-Api POST $path 400 @{}
    $hold=Test-Api POST $path 201 $check
    Test-Api POST movements 409 $move
    $held=Test-Api GET "production?status=hold&q=$uid" 200
    if ($held.heat -ne $check.heat) {throw 'Held job missing'}
    $check.verdict='pass'
    Test-Api POST $path 409 $check
    $check.previous=$hold.id
    $pass=Test-Api POST $path 201 $check
    $audit=Test-Api GET $path 200
    if ($audit.Count -ne 2 -or $audit[0].verdict -ne 'pass') {throw 'Inspection history lost'}
    $issue=@{id=[guid]::NewGuid();warehouse='W01';item='I02';delta=-0.1;reason='material';materialFor=$uid}
    $out=Test-Api POST movements 200 $issue
    $first=Test-Api POST movements 200 $move
    $issue.id=[guid]::NewGuid()
    Test-Api POST movements 409 $issue
    $check.previous=$pass.id
    Test-Api POST $path 409 $check
    $trace=Test-Api GET "movements?q=H$uid" 200
    if ($uid -notin $trace.job -or $uid -notin $trace.material) {throw 'Heat trace lost'}
    if ($first.balance -ne 1.25) {throw 'Job not posted'}
    $move.id=[guid]::NewGuid()
    Test-Api POST movements 409 $move
    $done=Test-Api GET "production?status=done&q=$uid" 200
    if (!$done.completed) {throw 'No completion'}
    $move.Remove('job')
    $move.delta=-2
    Test-Api POST movements 409 $move
    $move.order=$uid
    $move.line=1
    $move.reason='Delivery'
    $move.delta=-1
    $delivered=Test-Api POST movements 200 $move
    if ($delivered.balance -ne 0.25) {throw 'Delivery balance mismatch'}
    $move.delta=-0.5
    Test-Api POST movements 409 $move
    $details=Test-Api GET "orders/$uid" 200
    if ($details[0].remaining -ne 0.25 -or $details[0].unplanned -ne 0) {throw 'Outstanding quantities incorrect'}
    $move.order='B'+$uid
    $move.delta=1
    $move.id=[guid]::NewGuid()
    $received=Test-Api POST movements 200 $move
    Test-Api POST movements 409 $move
    $stock=Test-Api GET "inventory?q=$uid" 200
    if ($stock.quantity -ne 1.25) {throw 'Inconsistent stock'}
    $ownItem=Test-Api GET "directory/items?q=$uid" 200
    Test-Api POST directory/items 204 @{code=$uid;name=$uid;extra='kg';profile=@{threshold='5.5'};version=$ownItem.version}
    $added=Test-Api POST movements 200 @{id=[guid]::NewGuid();warehouse=$uid;item=$uid;delta=5;reason='reorder test'}
    $low=Test-Api GET "inventory?low=true&q=$uid" 200
    if ($low.item -ne $uid -or $low.threshold -ne 5.5) {throw 'Threshold filter failed'}
    $history=Test-Api GET "movements?q=$uid" 200
    if ($history.Count -ne 5) {throw 'Inconsistent movement history'}
    Test-Api GET 'attendance?month=2026-13' 400
    $sample=Test-Api GET 'attendance?month=2026-12&employee=E01' 200
    if (32400 -notin $sample.seconds) {throw 'Shift duration mismatch'}
    $null=Test-Api GET 'attendance?month=2026-12&employee=E02' 200
    $rights=Test-Api GET pay/access 200
    if(!$rights.lines -or !$rights.salary -or !$rights.review){throw 'Payroll access missing'}
    $null=Test-Api GET 'pay/list/lines?month=2026-10' 200
    $null=Test-Api GET 'pay/list/review?month=2026-10' 200
    $null=Test-Api GET 'pay/list/salary' 200
    Test-Api POST 'pay/submit?month=2026-10' 400 @{}
    Test-Api POST 'pay/request' 409 @{keys=@('N01')}
    $metrics=Test-Api GET dashboard 200
    if ($metrics.sales -lt 1 -or $metrics.jobs -lt 1) {throw 'Missing metrics'}
    Test-Api POST announcements 400 @{title=' ';body=''}
    Test-Api POST announcements 400 @{title='Too long';body=('x'*10001)}
    $published=Test-Api POST announcements 201 @{title=$uid;body='Team announcement'}
    $messages=Test-Api GET 'announcements?page=1' 200
    if ($messages[0].code -ne $published.code -or !$messages[0].published) {throw 'Announcement not first'}
    Test-Api DELETE "records/announcements/$($published.code)" 204
    Test-Api DELETE "records/announcements/$($published.code)" 409
    if(Test-Api GET "announcements/$($published.code)" 200){throw 'Deleted article is still visible'}
    # Independent requests must not issue the same stock twice.
    $handler=[System.Net.Http.HttpClientHandler]::new()
    $handler.CookieContainer=$client.Cookies
    $transport=[System.Net.Http.HttpClient]::new($handler)
    try {
        $transport.DefaultRequestHeaders.Add('X-Portal-Request','1')
        $pending=foreach ($n in 1..2) {
            $payload=@{id=[guid]::NewGuid();warehouse=$uid;item=$uid;delta=-4;reason='Parallel issue'} | ConvertTo-Json
            $body=[System.Net.Http.StringContent]::new($payload,[Text.Encoding]::UTF8,'application/json')
            $transport.PostAsync("$base/api/movements",$body)
        }
        $codes=@($pending | ForEach-Object { [int]$_.GetAwaiter().GetResult().StatusCode } | Sort-Object)
        if (($codes -join ',') -ne '200,409') {throw "Concurrent movement results: $codes"}
        $remaining=Invoke-TestSql "SELECT quantity FROM inventory WHERE warehouse='$uid' AND item='$uid'"
        if ([decimal]$remaining -ne 1) {throw 'Concurrent stock balance mismatch'}
        Write-Host 'Concurrent stock adjustment passed'
    } finally { $transport.Dispose() }
    Test-Api POST "orders/$uid/cancel" 409 @{reason='Has stock activity'}
    $order.kind='sale'
    $cancelCode='C'+$uid
    $order.code=$cancelCode
    $created=Test-Api POST orders 201 $order
    Test-Api POST "orders/$cancelCode/cancel" 400 @{reason=''}
    Test-Api POST "orders/$cancelCode/cancel" 204 @{reason='Test'}
    Test-Api POST "orders/$cancelCode/cancel" 409 @{reason='Test again'}
    $cancelled=Test-Api GET "orders?kind=sale&status=cancelled&q=$cancelCode" 200
    if (!$cancelled.cancelled -or $cancelled.reason -ne 'Test') {throw 'Cancelled order missing'}
    $none=Test-Api GET "orders?kind=sale&status=open&q=$cancelCode" 200
    if ($none) {throw 'Cancelled order is open'}
    $job.order=$cancelCode
    Test-Api POST production 409 $job
    $move.order=$cancelCode
    $move.id=[guid]::NewGuid()
    $move.delta=-1
    Test-Api POST movements 409 $move
    Test-Api GET 'reports/daily?month=2026-13' 400
    $daily=Test-Api GET 'reports/daily?month=2026-12' 200
    $partners=Test-Api GET 'reports/partners?month=2026-12' 200
    if ($daily.Count -ne 31 -or $daily[0].sales -lt 1 -or 'P01' -notin $partners.code) {throw 'Invalid monthly report'}
    $testPartner=@{code=('R'+$uid);name='=TEST,"Co"'}
    $null=Test-Api POST directory/partners 201 $testPartner
    $order.code='R'+$uid
    $order.partner=$testPartner.code
    $null=Test-Api POST orders 201 $order
    $csv=Invoke-WebRequest "$base/api/reports/partners?month=2026-12&csv=true" -WebSession $client
    $rows=([Text.Encoding]::UTF8.GetString($csv.RawContentStream.ToArray()).TrimStart([char]0xFEFF)) | ConvertFrom-Csv
    $match=$rows | Where-Object {$_.'取引先コード' -eq $testPartner.code}
    if ($match.'取引先名' -ne ("'"+$testPartner.name) -or [decimal]$match.'受注額 (USD)' -ne 17) {throw 'Invalid CSV'}
    Test-Api PUT accounts/demo01/temporary 400 @{current=$password;password=($password+'x')}
    Test-Api PUT "accounts/$uid/temporary" 400 @{current=($password+'x');password=($password+'y')}
    $adminClient=$client
    $client=New-Object Microsoft.PowerShell.Commands.WebRequestSession
    $newStaff=Test-Api POST login 200 @{login=$uid;password=$password}
    if (!$newStaff.pending) {throw 'New account has no initial password gate'}
    Test-Api GET 'directory/partners' 403
    Test-Api PUT password 204 @{current=$password;password=($password+'x')}
    $newStaff=Test-Api POST login 200 @{login=$uid;password=($password+'x')}
    if ($newStaff.pending) {throw 'Changed account still restricted'}
    $request=@{id=[guid]::NewGuid();category='paid';starts='2026-12-05';ends='2026-12-04';note='Test'}
    Test-Api POST leave 400 $request
    $request.ends='2026-12-06'
    $apply=Test-Api POST leave 201 $request
    $request.id=[guid]::NewGuid()
    Test-Api POST leave 409 $request
    Test-Api GET 'leave?scope=review' 403
    Test-Api PUT "leave/$($apply.id)" 403 @{status='approved'}
    Test-Api PUT "leave/$($apply.id)" 204 @{status='withdrawn'}
    $apply=Test-Api POST leave 201 $request
    $applicant=$client
    $client=$adminClient
    $queue=Test-Api GET 'leave?scope=review&status=pending' 200
    if ($apply.id -notin $queue.id) {throw 'Applicant not in queue'}
    Test-Api PUT "leave/$($apply.id)" 409 @{status='withdrawn'}
    Test-Api PUT "leave/$($apply.id)" 400 @{status='rejected'}
    Test-Api PUT "leave/$($apply.id)" 204 @{status='approved'}
    Test-Api PUT "leave/$($apply.id)" 409 @{status='approved'}
    $client=$applicant
    $result=Test-Api GET 'leave?scope=self' 200
    if ($result[0].status -ne 'approved' -or $result[0].reviewer -ne 'E01') {throw 'Missing leave decision'}
    Test-Api PUT "leave/$($apply.id)" 409 @{status='withdrawn'}
    $client=$adminClient
    $transfer=@{id=[guid]::NewGuid();warehouse=$uid;destination=$uid;item=$uid;delta=-0.25;reason='Relocation'}
    Test-Api POST movements 400 $transfer
    $transfer.destination='unknown'
    Test-Api POST movements 400 $transfer
    $transfer.destination='W01'
    $sent=Test-Api POST movements 200 $transfer
    if ($sent.balance -ne 0.75) {throw 'Transfer source mismatch'}
    Test-Api POST movements 409 $transfer
    $paired=Test-Api GET "movements?q=$uid" 200
    if ('W01' -notin $paired.counterpart -or $uid -notin $paired.counterpart) {throw 'Missing transfer links'}
    $pairTotal=Invoke-TestSql "SELECT sum(quantity) FROM inventory WHERE item='$uid'"
    if ([decimal]$pairTotal -ne 1) {throw 'Transfer did not conserve stock'}
    Test-Api GET 'search?q=%20' 400
    $matchesFound=Test-Api GET "search?q=$uid" 200
    foreach ($area in 'orders','employees','partners','production','purchases','items') {
        if ($area -notin $matchesFound.area) {throw "Missing lookup area: $area"}
    }
    $traceLookup=Test-Api GET "search?q=H$uid" 200
    if ($traceLookup.code -ne $uid) {throw 'Cannot find heat'}
    Test-Api PUT "accounts/$uid/temporary" 204 @{current=$password;password=($password+'y')}
    $events=Test-Api GET accounts/events 200
    if ($events[0].action -ne 'temporary' -or $events[0].login -ne $uid) {throw 'Account audit missing'}
    $client=$applicant
    if (Test-Api GET session 200) {throw 'Session valid after password reissue'}
    $pending=Test-Api POST login 200 @{login=$uid;password=($password+'y')}
    if (!$pending.pending) {throw 'Temporary password gate missing'}
    Test-Api GET 'dashboard' 403
    $client=$adminClient
    Test-Api POST logout 204
    if (Test-Api GET session 200) {throw 'Logged out user still present'}
    $staff=Test-Api POST login 200 @{login='demo02'; password=$password}
    if ($staff.admin) {throw 'Wrong staff role'}
    Test-Api POST directory/partners 403 @{code='NO';name='Denied'}
    Test-Api GET directory/employees 403
    Test-Api GET pay/list/salary 403
    Test-Api GET 'pay/list/lines?month=2026-10' 403
    Test-Api GET 'pay/list/review?month=2026-10' 403
    Test-Api POST 'pay/decide' 400 @{keys=@([guid]::NewGuid().ToString());stage=1}
    Test-Api GET "directory/partners/$uid/history" 403
    Test-Api POST orders 403 $order
    Test-Api POST "orders/$uid/cancel" 403 @{reason="Blocked"}
    Test-Api POST movements 403 $move
    Test-Api POST production 403 $job
    Test-Api POST $path 403 $check
    Test-Api GET 'attendance?month=2026-12&employee=E01' 403
    $active=Test-Api GET 'attendance/current' 200
    if ($active) {$null=Test-Api POST attendance/end 200 @{}}
    Test-Api POST attendance/end 409 @{}
    $start=Test-Api POST attendance/start 200 @{employee='E01'}
    Test-Api POST attendance/start 409 @{}
    $active=Test-Api GET 'attendance/current' 200
    if ($start.stamp -ne $active.started) {throw 'Punch mismatch'}
    $end=Test-Api POST attendance/end 200 @{}
    if ($end.stamp -le $start.stamp) {throw 'Invalid end time'}
    Test-Api POST attendance/end 409 @{}
    $month=([datetime]$start.stamp).ToUniversalTime().AddHours(9).ToString('yyyy-MM')
    $records=Test-Api GET "attendance?month=$month" 200
    if ('E01' -in $records.employee -or 'E02' -notin $records.employee) {throw 'Attendance isolation failed'}
    Test-Api GET 'directory/partners?size=0' 400
    Test-Api DELETE 'records/announcements/N01' 403
    Test-Api POST announcements 403 @{title='No';body='No'}
    Test-Api GET 'reports/daily?month=2026-12' 403
    $visible=Test-Api GET "search?q=$uid" 200
    if ('employees' -in $visible.area) {throw 'Search disclosed employee details'}
    Test-Api GET accounts 403
    Test-Api PUT accounts/demo01/enabled 403 @{enabled=$false}
    Test-Api PUT password 204 @{current=$password; password=($password+'!')}
    if (Test-Api GET session 200) {throw 'Password session still valid'}
    $staff=Test-Api POST login 200 @{login='demo02';password=($password+'!')}
    Set-TestUser demo02 E02 staff
    if (Test-Api GET session 200) {throw 'Revoked cookie accepted'}
    if ($Browser) {
        if (!(Test-Path "$env:ASPNETCORE_WEBROOT/index.html")) {throw 'Build Angular before browser tests'}
        # Start the browser suite with fresh rate-limit counters and the same isolated data.
        $api.Kill()
        $api.WaitForExit()
        $api=Start-Process Back/bin/Debug/net10.0/Portal.exe -ArgumentList '--urls',$base -WindowStyle Hidden -PassThru
        $ready=$false
        for ($i=0; $i -lt 25; $i++) {
            if ($api.HasExited) {throw 'Browser server failed to start'}
            try { $null=Invoke-RestMethod "$base/api/modules" -TimeoutSec 3; $ready=$true; break }
            catch { Start-Sleep -Milliseconds 400 }
        }
        if (!$ready) {throw 'Browser server did not start'}
        $env:ConnectionStrings__Provision=$null
        $env:ConnectionStrings__Portal=$null
        $env:PGPASSFILE=$null
        $env:PORTAL_TEST_EMPLOYEE=$uid
        $env:PORTAL_TEST_PASSWORD=$password
        Push-Location Front
        try {
            & ./node_modules/.bin/playwright.cmd test --workers=1 --reporter=list
            if ($LASTEXITCODE -ne 0) {throw 'Browser tests failed'}
        } finally {
            Pop-Location
            $env:PORTAL_TEST_EMPLOYEE=$null
            $env:PORTAL_TEST_PASSWORD=$null
        }
    }
} finally { if (!$api.HasExited) { $api.Kill(); $api.WaitForExit() } }
