#Requires -Version 5.1
<#
.SYNOPSIS
  Prove a govcloud user marked govcloud.mfa=required cannot obtain an authorization code without OTP (SEC-01 / P055).

.DESCRIPTION
  Reads Keycloak admin credentials from deploy/compose/.env. Checks the imported browser flow and OTP policy,
  creates a temporary user with govcloud.mfa=required and no OTP credential, posts the browser login, and
  passes only when Keycloak does not redirect with an authorization code. Deletes the user afterward.
  Does not print passwords, admin tokens, or access tokens.

.PARAMETER KeycloakBaseUrl
  Base URL for Keycloak (default http://127.0.0.1:8080).

.EXIT CODES
  0 — login stopped before an authorization code (OTP or equivalent challenge)
  1 — Keycloak answered, but the denial check failed
  2 — Keycloak was not reachable
#>
[CmdletBinding()]
param(
    [string]$KeycloakBaseUrl = 'http://127.0.0.1:8080'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ComposeDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$EnvFile = Join-Path $ComposeDir '.env'
$EnvExample = Join-Path $ComposeDir '.env.example'
$Base = $KeycloakBaseUrl.TrimEnd('/')
$script:AdminToken = $null
$script:ProbeUserId = $null

function Read-DotEnvKeys {
    param([string[]]$Paths)

    $values = @{}
    foreach ($path in $Paths) {
        if (-not (Test-Path -LiteralPath $path)) {
            continue
        }
        Get-Content -LiteralPath $path | ForEach-Object {
            $line = $_.Trim()
            if ($line.Length -eq 0 -or $line.StartsWith('#')) {
                return
            }
            $eq = $line.IndexOf('=')
            if ($eq -lt 1) {
                return
            }
            $key = $line.Substring(0, $eq).Trim()
            $val = $line.Substring($eq + 1).Trim()
            if (-not $values.ContainsKey($key)) {
                $values[$key] = $val
            }
        }
    }
    return $values
}

function Fail([string]$Message) {
    Write-Error $Message
    exit 1
}

function Get-HttpStatusFromError($ErrorRecord) {
    $response = $ErrorRecord.Exception.Response
    if ($null -eq $response) {
        return $null
    }
    try {
        return [int]$response.StatusCode
    }
    catch {
        return $null
    }
}

function Test-KeycloakReachable {
    try {
        $null = Invoke-WebRequest -Uri ($Base + '/realms/master') -UseBasicParsing -TimeoutSec 5
        return $true
    }
    catch [System.Net.WebException] {
        if ($null -eq $_.Exception.Response) {
            return $false
        }
        return $true
    }
    catch {
        return $false
    }
}

function Get-AdminToken([hashtable]$EnvValues) {
    foreach ($name in @('KEYCLOAK_ADMIN', 'KEYCLOAK_ADMIN_PASSWORD')) {
        if (-not $EnvValues.ContainsKey($name) -or [string]::IsNullOrWhiteSpace($EnvValues[$name])) {
            Fail "Missing $name. Set it in deploy/compose/.env."
        }
    }

    $body = @{
        grant_type = 'password'
        client_id  = 'admin-cli'
        username   = $EnvValues['KEYCLOAK_ADMIN']
        password   = $EnvValues['KEYCLOAK_ADMIN_PASSWORD']
    }
    try {
        $token = Invoke-RestMethod -Method Post -Uri ($Base + '/realms/master/protocol/openid-connect/token') -Body $body -ContentType 'application/x-www-form-urlencoded' -TimeoutSec 15
    }
    catch {
        $status = Get-HttpStatusFromError $_
        Fail "Keycloak admin token request failed (HTTP $status). Check KEYCLOAK_ADMIN in deploy/compose/.env."
    }

    if (-not $token.PSObject.Properties['access_token'] -or [string]::IsNullOrWhiteSpace([string]$token.access_token)) {
        Fail 'Keycloak admin token response did not include an access token.'
    }

    return [string]$token.access_token
}

function Invoke-AdminJson {
    param(
        [string]$Method,
        [string]$Uri,
        [string]$Body
    )

    $headers = @{ Authorization = "Bearer $($script:AdminToken)" }
    try {
        if ([string]::IsNullOrEmpty($Body)) {
            return Invoke-WebRequest -Method $Method -Uri $Uri -Headers $headers -UseBasicParsing -TimeoutSec 20
        }
        return Invoke-WebRequest -Method $Method -Uri $Uri -Headers $headers -Body $Body -ContentType 'application/json; charset=utf-8' -UseBasicParsing -TimeoutSec 20
    }
    catch {
        $status = Get-HttpStatusFromError $_
        Fail "Keycloak admin $Method failed (HTTP $status) for $Uri."
    }
}

function Assert-RealmMfa {
    $realmResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud')
    $realm = $realmResponse.Content | ConvertFrom-Json
    if ([string]$realm.browserFlow -ne 'govcloud-browser') {
        Fail "Realm browserFlow is '$($realm.browserFlow)', not govcloud-browser. Re-import govcloud (IGNORE_EXISTING skips an existing realm)."
    }
    if ([string]$realm.otpPolicyType -ne 'totp' -or [string]$realm.otpPolicyAlgorithm -ne 'HmacSHA256' -or [int]$realm.otpPolicyDigits -ne 6 -or [int]$realm.otpPolicyPeriod -ne 30) {
        Fail 'Realm OTP policy is not TOTP HmacSHA256 6/30. Re-import govcloud.'
    }

    $flowsResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud/authentication/flows')
    $flows = ConvertFrom-JsonArray -Json $flowsResponse.Content
    $browser = $flows |
        Where-Object { [string](Get-NotePropertyValue -Object $_ -Name 'alias') -eq 'govcloud-browser' } |
        Select-Object -First 1
    if ($null -eq $browser) {
        Fail 'Authentication flow govcloud-browser is missing. Re-import govcloud.'
    }

    $execResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud/authentication/flows/govcloud-browser-conditional-otp/executions')
    $executions = ConvertFrom-JsonArray -Json $execResponse.Content
    $condition = $executions |
        Where-Object { [string](Get-NotePropertyValue -Object $_ -Name 'providerId') -eq 'conditional-user-attribute' } |
        Select-Object -First 1
    $configId = Get-NotePropertyValue -Object $condition -Name 'authenticationConfig'
    if ($null -eq $condition -or [string]::IsNullOrWhiteSpace([string]$configId)) {
        Fail 'conditional-user-attribute is not configured on govcloud-browser-conditional-otp.'
    }

    $configResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud/authentication/config/' + [string]$configId)
    $configRoot = $configResponse.Content | ConvertFrom-Json
    $config = Get-NotePropertyValue -Object $configRoot -Name 'config'
    $attributeName = Get-NotePropertyValue -Object $config -Name 'attribute_name'
    $attributeValue = Get-NotePropertyValue -Object $config -Name 'attribute_expected_value'
    if ([string]$attributeName -ne 'govcloud.mfa' -or [string]$attributeValue -ne 'required') {
        Fail 'Conditional OTP is not bound to govcloud.mfa=required.'
    }

    $clientsResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud/clients?clientId=govcloud-web')
    $web = ConvertFrom-JsonArray -Json $clientsResponse.Content | Select-Object -First 1
    $overrides = Get-NotePropertyValue -Object $web -Name 'authenticationFlowBindingOverrides'
    $bound = [string](Get-NotePropertyValue -Object $overrides -Name 'browser')
    $browserId = [string](Get-NotePropertyValue -Object $browser -Name 'id')
    if ($bound -ne 'govcloud-browser' -and $bound -ne $browserId) {
        Fail 'govcloud-web is not bound to govcloud-browser.'
    }

    $machineResponse = Invoke-AdminJson -Method Get -Uri ($Base + '/admin/realms/govcloud/clients?clientId=govcloud-machine')
    $machine = ConvertFrom-JsonArray -Json $machineResponse.Content | Select-Object -First 1
    $standard = [bool](Get-NotePropertyValue -Object $machine -Name 'standardFlowEnabled')
    $implicit = [bool](Get-NotePropertyValue -Object $machine -Name 'implicitFlowEnabled')
    $direct = [bool](Get-NotePropertyValue -Object $machine -Name 'directAccessGrantsEnabled')
    $service = [bool](Get-NotePropertyValue -Object $machine -Name 'serviceAccountsEnabled')
    if ($standard -or $implicit -or $direct -or -not $service) {
        Fail 'govcloud-machine is no longer non-interactive.'
    }
}

function ConvertFrom-JsonArray {
    param([Parameter(Mandatory)][string]$Json)

    # Windows PowerShell can collapse JSON arrays oddly; wrap so the array is always a property.
    $wrapped = "{`"items`":$Json}" | ConvertFrom-Json
    $items = Get-NotePropertyValue -Object $wrapped -Name 'items'
    if ($null -eq $items) {
        return @()
    }

    if ($items -is [System.Array]) {
        return @($items)
    }

    return @($items)
}

function Get-NotePropertyValue {
    param(
        [object]$Object,
        [Parameter(Mandatory)][string]$Name
    )

    if ($null -eq $Object) {
        return $null
    }

    # Select-Object / ConvertFrom-Json can wrap a single hit as a one-element array.
    if ($Object -is [System.Array] -and $Object.Length -eq 1) {
        $Object = $Object[0]
    }

    $property = $Object.PSObject.Properties | Where-Object { $_.Name -eq $Name } | Select-Object -First 1
    if ($null -eq $property) {
        return $null
    }

    return $property.Value
}

function New-ProbeUser {
    $username = 'mfa-denial-' + ([guid]::NewGuid().ToString('N'))
    $passwordBytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($passwordBytes)
    $password = [Convert]::ToBase64String($passwordBytes)

    $payloadObject = @{
        username        = $username
        enabled         = $true
        emailVerified   = $true
        email           = ($username + '@example.test')
        firstName       = 'Mfa'
        lastName        = 'Probe'
        requiredActions = @()
        attributes      = @{ 'govcloud.mfa' = @('required') }
        credentials     = @(@{ type = 'password'; value = $password; temporary = $false })
    }
    $payload = $payloadObject | ConvertTo-Json -Depth 6 -Compress
    $created = Invoke-AdminJson -Method Post -Uri ($Base + '/admin/realms/govcloud/users') -Body $payload
    $location = [string]$created.Headers['Location']
    if ([string]::IsNullOrWhiteSpace($location)) {
        Fail 'Keycloak did not return the probe user location.'
    }
    $script:ProbeUserId = $location.TrimEnd('/').Split('/')[-1]
    return @{ Username = $username; Password = $password }
}

function Remove-ProbeUser {
    if ([string]::IsNullOrWhiteSpace($script:ProbeUserId) -or [string]::IsNullOrWhiteSpace($script:AdminToken)) {
        return
    }
    try {
        $headers = @{ Authorization = "Bearer $($script:AdminToken)" }
        $null = Invoke-WebRequest -Method Delete -Uri ($Base + '/admin/realms/govcloud/users/' + $script:ProbeUserId) -Headers $headers -UseBasicParsing -TimeoutSec 20
    }
    catch {
        Write-Warning ("Could not delete MFA probe user (HTTP {0})." -f (Get-HttpStatusFromError $_))
    }
}

function Get-HtmlAttributeValue([string]$Tag, [string]$Name) {
    $match = [regex]::Match($Tag, ('{0}="([^"]*)"' -f [regex]::Escape($Name)), 'IgnoreCase')
    if (-not $match.Success) {
        return $null
    }
    return [System.Net.WebUtility]::HtmlDecode($match.Groups[1].Value)
}

function Get-LoginForm([string]$Html) {
    $form = [regex]::Match($Html, '<form\b[^>]*action="([^"]+)"[^>]*>[\s\S]*?</form>', 'IgnoreCase')
    if (-not $form.Success) {
        # Fallback: Keycloak themes may omit a clean closing tag in truncated bodies.
        $form = [regex]::Match($Html, '<form\b[^>]*action="([^"]+)"[^>]*>', 'IgnoreCase')
        if (-not $form.Success) {
            return $null
        }
        $formHtml = $Html.Substring($form.Index)
        $action = [System.Net.WebUtility]::HtmlDecode($form.Groups[1].Value)
    }
    else {
        $formHtml = $form.Value
        $action = [System.Net.WebUtility]::HtmlDecode($form.Groups[1].Value)
    }

    $fields = @{}
    foreach ($input in [regex]::Matches($formHtml, '<input\b[^>]*>', 'IgnoreCase')) {
        $tag = $input.Value
        $type = ([string](Get-HtmlAttributeValue $tag 'type')).ToLowerInvariant()
        $name = Get-HtmlAttributeValue $tag 'name'
        if ([string]::IsNullOrWhiteSpace($name)) {
            continue
        }
        if ($type -eq 'submit' -or $type -eq 'button' -or $type -eq 'image') {
            # Keycloak's authenticate endpoint expects the submit control (`login`) in the body.
            if ($type -eq 'submit' -and -not [string]::IsNullOrWhiteSpace($name)) {
                $value = Get-HtmlAttributeValue $tag 'value'
                if ($null -eq $value) {
                    $value = ''
                }
                $fields[$name] = $value
            }
            continue
        }
        if ($name -eq 'otp' -or $name -eq 'totp') {
            $fields['__otp'] = $name
            continue
        }
        $fields[$name] = Get-HtmlAttributeValue $tag 'value'
        if ($null -eq $fields[$name]) {
            $fields[$name] = ''
        }
    }
    return @{ Action = $action; Fields = $fields }
}

function Resolve-KeycloakUri([Uri]$Current, [string]$Next) {
    if ([string]::IsNullOrWhiteSpace($Next)) {
        return $null
    }
    $decoded = [System.Net.WebUtility]::HtmlDecode($Next)
    if ([System.Uri]::IsWellFormedUriString($decoded, [System.UriKind]::Absolute)) {
        return $decoded
    }
    return (New-Object System.Uri ($Current, $decoded)).AbsoluteUri
}

function Test-CodeIssued([string]$Location) {
    if ([string]::IsNullOrWhiteSpace($Location)) {
        return $false
    }
    return $Location -match '(?:^|[?&])code='
}

function Test-OtpChallenge([string]$Text) {
    if ([string]::IsNullOrWhiteSpace($Text)) {
        return $false
    }

    return $Text -match 'name="otp"|name="totp"|id="kc-totp-secret-key"|CONFIGURE_TOTP|execution=CONFIGURE_TOTP|execution=otp|login-actions/authenticate.*otp'
}

function Assert-BrowserDeniesToken([string]$Username, [string]$Password) {
    # HttpClient/WebRequest cookie handling against Keycloak 26 is unreliable on this host.
    # curl.exe preserves the AUTH_SESSION cookies correctly for the authenticate POST.
    $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
    if ($null -eq $curl) {
        Fail 'curl.exe is required for the live SEC-01 browser denial check.'
    }

    $verifierBytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($verifierBytes)
    $verifier = ([Convert]::ToBase64String($verifierBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $challenge = ([Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($verifier)))).TrimEnd('=').Replace('+', '-').Replace('/', '_')
    $redirect = [Uri]::EscapeDataString('http://127.0.0.1:5204/')
    $authUri = '{0}/realms/govcloud/protocol/openid-connect/auth?client_id=govcloud-web&redirect_uri={1}&response_type=code&scope=openid&state=mfa-denial&nonce=mfa-denial&code_challenge={2}&code_challenge_method=S256' -f $Base, $redirect, [Uri]::EscapeDataString($challenge)

    $cookieJar = Join-Path ([System.IO.Path]::GetTempPath()) ('govcloud-mfa-' + [guid]::NewGuid().ToString('N') + '.jar')
    $headerFile = Join-Path ([System.IO.Path]::GetTempPath()) ('govcloud-mfa-' + [guid]::NewGuid().ToString('N') + '.hdr')
    $bodyFile = Join-Path ([System.IO.Path]::GetTempPath()) ('govcloud-mfa-' + [guid]::NewGuid().ToString('N') + '.html')

    try {
        $loginHtml = & curl.exe -s -c $cookieJar -b $cookieJar $authUri
        if ([string]::IsNullOrWhiteSpace($loginHtml)) {
            Fail 'Keycloak did not return a browser login page.'
        }
        if (Test-OtpChallenge $loginHtml) {
            return
        }

        $form = Get-LoginForm $loginHtml
        if ($null -eq $form) {
            Fail 'Browser login page did not contain a password form.'
        }

        $action = [System.Net.WebUtility]::HtmlDecode([string]$form.Action)
        $argList = @(
            '-s', '-D', $headerFile, '-o', $bodyFile,
            '-c', $cookieJar, '-b', $cookieJar,
            '-X', 'POST', $action,
            '--data-urlencode', ("username={0}" -f $Username),
            '--data-urlencode', ("password={0}" -f $Password)
        )
        foreach ($key in @($form.Fields.Keys)) {
            if ($key -eq '__otp' -or $key -eq 'username' -or $key -eq 'password') {
                continue
            }
            $argList += @('--data-urlencode', ('{0}={1}' -f $key, [string]$form.Fields[$key]))
        }
        if (-not $form.Fields.ContainsKey('credentialId')) {
            $argList += @('--data-urlencode', 'credentialId=')
        }
        if (-not $form.Fields.ContainsKey('login')) {
            $argList += @('--data-urlencode', 'login=Login')
        }

        $null = & curl.exe @argList
        $headers = Get-Content -LiteralPath $headerFile -Raw -ErrorAction SilentlyContinue
        $postBody = Get-Content -LiteralPath $bodyFile -Raw -ErrorAction SilentlyContinue
        $location = $null
        if ($headers -match '(?im)^Location:\s*(.+)$') {
            $location = $Matches[1].Trim()
        }

        if (Test-CodeIssued $location) {
            Fail 'Keycloak issued an authorization code without a second factor.'
        }
        if (Test-OtpChallenge $location) {
            return
        }
        if (Test-OtpChallenge $postBody) {
            return
        }
        if ($location -match 'required-action\?execution=VERIFY_PROFILE') {
            Fail 'Password login reached VERIFY_PROFILE instead of OTP. Probe profile fields are incomplete.'
        }
        if ($postBody -match 'Invalid username or password|نام کاربری یا کلمه عبور نادرست') {
            Fail 'Probe user credentials were rejected before an OTP challenge.'
        }

        Fail ("Password login did not reach an OTP challenge. Location={0}" -f $(if ($location) { $location } else { '(none)' }))
    }
    finally {
        Remove-Item -LiteralPath $cookieJar, $headerFile, $bodyFile -Force -ErrorAction SilentlyContinue
    }
}

if (-not (Test-KeycloakReachable)) {
    Write-Error "Keycloak is not reachable at $Base. Live SEC-01 was not verified."
    exit 2
}

$envValues = Read-DotEnvKeys @($EnvFile, $EnvExample)
$script:AdminToken = Get-AdminToken $envValues

try {
    Assert-RealmMfa
    $probe = New-ProbeUser
    Assert-BrowserDeniesToken $probe.Username $probe.Password
}
finally {
    Remove-ProbeUser
}

Write-Output 'MFA denial check passed: govcloud.mfa=required did not receive an authorization code.'
exit 0
