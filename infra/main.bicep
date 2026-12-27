targetScope = 'subscription'

@description('Name of the azd environment. Used in resource names and tags.')
@minLength(1)
@maxLength(40)
param environmentName string

param location string

@description('Anthropic API key for the agent. Set it with: azd env set ANTHROPIC_API_KEY <key>')
@secure()
param anthropicApiKey string

@description('Claude model the agent uses.')
param anthropicModel string = 'claude-opus-5-6'

@description('Client ID of an existing Entra app registration for sign-in. Leave empty to create one, which needs permission to create app registrations.')
param authClientId string = ''

@description('Set by azd: whether each container app already exists, so provisioning keeps its current image.')
param mcpExists bool = false
param agentExists bool = false

var token = toLower(uniqueString(subscription().id, environmentName, location))
var tags = { 'azd-env-name': environmentName }

resource group 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${environmentName}'
  location: location
  tags: tags
}

module resources 'resources.bicep' = {
  scope: group
  params: {
    location: location
    tags: tags
    token: token
    anthropicApiKey: anthropicApiKey
    anthropicModel: anthropicModel
    authClientId: authClientId
    mcpExists: mcpExists
    agentExists: agentExists
  }
}

output AZURE_RESOURCE_GROUP string = group.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.registryEndpoint
output AGENT_URL string = resources.outputs.agentUrl
output MCP_INTERNAL_URL string = resources.outputs.mcpUrl
output AUTH_CLIENT_ID string = resources.outputs.authClientId
