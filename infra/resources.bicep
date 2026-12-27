param location string
param tags object
@minLength(13)
param token string
@secure()
param anthropicApiKey string
param anthropicModel string
param authClientId string
param mcpExists bool
param agentExists bool

var mcpName = 'ca-mcp-${token}'
var agentName = 'ca-agent-${token}'

// One identity for both apps: pulls images, and stands in for the sign-in client secret.
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-mcpagent-${token}'
  location: location
  tags: tags
}

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${token}'
  location: location
  tags: tags
  properties: { sku: { name: 'PerGB2018' }, retentionInDays: 30 }
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${token}'
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

var acrPullRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, identity.id, acrPullRole)
  scope: registry
  properties: { roleDefinitionId: acrPullRole, principalId: identity.properties.principalId, principalType: 'ServicePrincipal' }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'cae-${token}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: { destination: 'azure-monitor' } // sent below, without a workspace key
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
  }
}

resource logs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'logs'
  scope: environment
  properties: {
    workspaceId: workspace.id
    logs: [
      { category: 'ContainerAppConsoleLogs', enabled: true }
      { category: 'ContainerAppSystemLogs', enabled: true }
    ]
  }
}

// --- MCP server: internal ingress only, reachable from apps in this environment, not the internet.
module mcpImage 'modules/current-image.bicep' = { params: { exists: mcpExists, name: mcpName } }

resource mcp 'Microsoft.App/containerApps@2024-03-01' = {
  name: mcpName
  location: location
  tags: union(tags, { 'azd-service-name': 'mcp' })
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${identity.id}': {} } }
  dependsOn: [acrPull]
  properties: {
    managedEnvironmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: false, targetPort: 8080, transport: 'auto', allowInsecure: false }
      registries: [{ server: registry.properties.loginServer, identity: identity.id }]
    }
    template: {
      containers: [
        {
          name: 'mcp'
          image: empty(mcpImage.outputs.image) ? 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest' : mcpImage.outputs.image
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          // SQLite in the container: reseeded with sample data whenever the container starts.
          env: [{ name: 'LOCALDB_PATH', value: '/data/localdb.sqlite' }]
          probes: empty(mcpImage.outputs.image) ? [] : [
            { type: 'Liveness', httpGet: { path: '/healthz', port: 8080 }, periodSeconds: 20 }
            { type: 'Readiness', httpGet: { path: '/healthz', port: 8080 }, periodSeconds: 10 }
          ]
        }
      ]
      // One replica: the SQLite file lives in this one container.
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
}

// --- Agent: public chat page behind Entra sign-in.
var agentUrl = 'https://${agentName}.${environment.properties.defaultDomain}'
// Not a secret: built-in auth reads the managed identity's client ID from this setting
// and uses that identity in place of a client secret.
var signInSetting = 'override-use-mi-fic-assertion-client-id'

module registration 'modules/app-registration.bicep' = if (empty(authClientId)) {
  params: { name: 'mcpagent-${token}', appUrl: agentUrl, identityPrincipalId: identity.properties.principalId }
}
var signInClientId = empty(authClientId) ? registration!.outputs.clientId : authClientId

module agentImage 'modules/current-image.bicep' = { params: { exists: agentExists, name: agentName } }

resource agent 'Microsoft.App/containerApps@2024-03-01' = {
  name: agentName
  location: location
  tags: union(tags, { 'azd-service-name': 'agent' })
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${identity.id}': {} } }
  dependsOn: [acrPull]
  properties: {
    managedEnvironmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, transport: 'auto', allowInsecure: false }
      registries: [{ server: registry.properties.loginServer, identity: identity.id }]
      secrets: [
        { name: 'anthropic-api-key', value: anthropicApiKey }
        #disable-next-line use-secure-value-for-secure-inputs // a client ID, not a secret
        { name: signInSetting, value: identity.properties.clientId }
      ]
    }
    template: {
      containers: [
        {
          name: 'agent'
          image: empty(agentImage.outputs.image) ? 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest' : agentImage.outputs.image
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ANTHROPIC_API_KEY', secretRef: 'anthropic-api-key' }
            { name: 'ANTHROPIC_MODEL', value: anthropicModel }
            { name: 'MCP_URL', value: 'https://${mcp.properties.configuration.ingress.fqdn}/mcp' }
          ]
          probes: empty(agentImage.outputs.image) ? [] : [
            { type: 'Liveness', httpGet: { path: '/healthz', port: 8080 }, periodSeconds: 20 }
            { type: 'Readiness', httpGet: { path: '/healthz', port: 8080 }, periodSeconds: 10 }
          ]
        }
      ]
      // One replica: chat histories are kept in memory.
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
}

resource agentAuth 'Microsoft.App/containerApps/authConfigs@2024-10-02-preview' = {
  parent: agent
  name: 'current'
  properties: {
    platform: { enabled: true }
    globalValidation: { redirectToProvider: 'azureactivedirectory', unauthenticatedClientAction: 'RedirectToLoginPage' }
    identityProviders: {
      azureActiveDirectory: {
        enabled: true
        registration: {
          clientId: signInClientId
          clientSecretSettingName: signInSetting
          openIdIssuer: '${az.environment().authentication.loginEndpoint}${tenant().tenantId}/v2.0'
        }
        validation: { defaultAuthorizationPolicy: { allowedApplications: [] } }
      }
    }
    login: { tokenStore: { enabled: false } }
  }
}

output registryEndpoint string = registry.properties.loginServer
output agentUrl string = agentUrl
output mcpUrl string = 'https://${mcp.properties.configuration.ingress.fqdn}/mcp'
output authClientId string = signInClientId
