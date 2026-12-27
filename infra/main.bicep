targetScope = 'subscription'

@description('Name of the azd environment. Used in resource names and tags.')
@minLength(1)
@maxLength(40)
param environmentName string

param location string

@description('Chat model deployed to Azure OpenAI and used by the agent.')
param chatModelName string = 'gpt-5.4-mini'
param chatModelVersion string = '2026-03-17'
@description('DataZoneStandard keeps processing in the data zone (US/EU). GlobalStandard may process anywhere.')
param chatModelSku string = 'DataZoneStandard'
@description('Thousands of tokens per minute for the chat deployment.')
param chatCapacity int = 30

@description('Set by azd: the signed-in user, granted model access so the agent also runs locally with az login. Leave empty to skip.')
param principalId string = ''
@allowed(['User', 'ServicePrincipal'])
param principalType string = 'User'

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
    chatModelName: chatModelName
    chatModelVersion: chatModelVersion
    chatModelSku: chatModelSku
    chatCapacity: chatCapacity
    principalId: principalId
    principalType: principalType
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
output AZURE_OPENAI_ENDPOINT string = resources.outputs.openAiEndpoint
output AZURE_OPENAI_DEPLOYMENT string = resources.outputs.chatDeployment
