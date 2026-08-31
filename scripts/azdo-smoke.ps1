<#
.SYNOPSIS
  Smoke-tests a least-privilege Azure DevOps Server account: create a repository,
  read board items, read pipeline results.

.DESCRIPTION
  Uses PAT auth (Basic with an empty username), which is what bd's `--auth pat`
  mode does. Every api-version here is 7.1 — the releasedVersion this server
  reports for all five resources, confirmed via OPTIONS on 2026-08-30. See
  ../fixtures/onprem/README.md.

.EXAMPLE
  .\azdo-smoke.ps1 -Pat $env:PLUMB_PAT
  .\azdo-smoke.ps1 -Pat $env:PLUMB_PAT -NewRepoName bd-scratch
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $Pat,
  [string] $BaseUrl     = 'http://10.0.0.10/DefaultCollection',
  [string] $Project     = 'Test',
  [string] $NewRepoName,          # omit to skip repository creation
  [string] $ApiVersion  = '7.1'
)

$ErrorActionPreference = 'Stop'

# PAT over Basic: username empty, password = token.
$headers = @{
  Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes(":$Pat"))
}

function Invoke-Azdo {
  param([string]$Path, [string]$Method = 'GET', $Body)
  $uri = "$BaseUrl/$Project/_apis/$Path"
  $uri += ($(if ($uri -match '\?') { '&' } else { '?' })) + "api-version=$ApiVersion"
  $args = @{ Uri = $uri; Headers = $headers; Method = $Method; UseBasicParsing = $true }
  if ($Body) {
    $args.Body        = ($Body | ConvertTo-Json -Depth 10)
    $args.ContentType = 'application/json'
  }
  # The server is plain HTTP on an isolated Hyper-V NAT switch. On anything
  # reachable from a real network this flag is a red flag, not a convenience.
  $args.AllowUnencryptedAuthentication = $true
  Invoke-RestMethod @args
}

# --- 1. repositories ------------------------------------------------------------
Write-Host "`n== Repositories ==" -ForegroundColor Cyan
$repos = Invoke-Azdo 'git/repositories'
$repos.value | Select-Object name, defaultBranch, size | Format-Table -AutoSize

if ($NewRepoName) {
  if ($repos.value.name -contains $NewRepoName) {
    Write-Host "'$NewRepoName' already exists, not creating." -ForegroundColor DarkGray
  } else {
    Write-Host "Creating '$NewRepoName'..." -ForegroundColor Cyan
    $new = Invoke-Azdo 'git/repositories' -Method POST -Body @{ name = $NewRepoName }
    "  created: $($new.name)  id=$($new.id)"
    "  clone:   $($new.remoteUrl)"
  }
}

# --- 2. board items -------------------------------------------------------------
# Work items come back in two steps: WIQL returns ids, then a batch GET hydrates
# them. There is no single call that returns fields from a query.
Write-Host "`n== Board items ==" -ForegroundColor Cyan
$wiql = Invoke-Azdo 'wit/wiql' -Method POST -Body @{
  query = "SELECT [System.Id] FROM WorkItems
           WHERE [System.TeamProject] = '$Project'
           ORDER BY [System.ChangedDate] DESC"
}
$ids = @($wiql.workItems.id | Select-Object -First 20)

if (-not $ids) {
  Write-Host "No work items in '$Project' yet." -ForegroundColor DarkGray
} else {
  $fields = 'System.Id,System.WorkItemType,System.Title,System.State,System.AssignedTo'
  $items  = Invoke-Azdo "wit/workitems?ids=$($ids -join ',')&fields=$fields"
  $items.value | ForEach-Object {
    [pscustomobject]@{
      Id    = $_.fields.'System.Id'
      Type  = $_.fields.'System.WorkItemType'
      State = $_.fields.'System.State'
      Title = $_.fields.'System.Title'
    }
  } | Format-Table -AutoSize
}

# --- 3. pipeline results --------------------------------------------------------
Write-Host "`n== Pipeline results ==" -ForegroundColor Cyan
$defs = Invoke-Azdo 'build/definitions'
if (-not $defs.value) {
  Write-Host "No build definitions in '$Project' yet." -ForegroundColor DarkGray
} else {
  $defs.value | Select-Object id, name, queueStatus | Format-Table -AutoSize
  $builds = Invoke-Azdo 'build/builds?$top=10&queryOrder=finishTimeDescending'
  if ($builds.value) {
    $builds.value | Select-Object buildNumber, status, result, finishTime,
      @{n='definition';e={$_.definition.name}} | Format-Table -AutoSize
  } else {
    Write-Host "Definitions exist but nothing has run." -ForegroundColor DarkGray
  }
}

Write-Host "`nDone." -ForegroundColor Green
