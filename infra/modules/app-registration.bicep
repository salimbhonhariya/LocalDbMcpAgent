extension microsoftGraphV1

param name string
param appUrl string
param identityPrincipalId string

resource app 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: name
  displayName: 'Store Assistant (${name})'
  signInAudience: 'AzureADMyOrg'
  web: {
    redirectUris: ['${appUrl}/.auth/login/aad/callback']
    implicitGrantSettings: { enableIdTokenIssuance: true }
  }

  // The app's managed identity stands in for a client secret.
  resource credential 'federatedIdentityCredentials@v1.0' = {
    name: '${app.uniqueName}/managed-identity'
    audiences: ['api://AzureADTokenExchange']
    issuer: '${environment().authentication.loginEndpoint}${tenant().tenantId}/v2.0'
    subject: identityPrincipalId
  }
}

resource servicePrincipal 'Microsoft.Graph/servicePrincipals@v1.0' = {
  appId: app.appId
}

output clientId string = app.appId
