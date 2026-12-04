using System;
using System.Collections.Generic;
using Microsoft.Azure.Cosmos;
using Shouldly;
using Wemogy.Infrastructure.Database.Cosmos.Factories;
using Wemogy.Infrastructure.Database.Cosmos.Serialization;
using Wemogy.Infrastructure.Database.Cosmos.UnitTests.Abstractions;
using Wemogy.Infrastructure.Database.Cosmos.UnitTests.Constants;
using Xunit;

namespace Wemogy.Infrastructure.Database.Cosmos.UnitTests.Factories;

public class CosmosClientFactoryTests : CosmosUnitTestBase
{
    [Fact]
    public void FromConnectionString_ShouldWorkForEmulator()
    {
        // Arrange

        // Act
        var cosmosClient = AzureCosmosClientFactory.FromConnectionString(
            ConnectionString,
            true,
            applicationName: "test-app-name");

        // Assert
        cosmosClient.ShouldNotBeNull();
    }

    [Fact]
    public void FromConnectionString_InitializesContainers_ShouldWorkForEmulator()
    {
        // Arrange

        // Act
        var cosmosClient = AzureCosmosClientFactory.FromConnectionString(
            ConnectionString,
            true,
            new List<(string, string)> { (TestingConstants.DatabaseName, "users") },
            "test-app-name");

        // Assert
        cosmosClient.ShouldNotBeNull();
    }

    // A client connects on first use only, so these need no reachable account.
    private const string OfflineConnectionString = "AccountEndpoint=https://localhost:8081/;AccountKey=dGVzdA==;";

    [Fact]
    public void FromConnectionString_ShouldCloseIdleConnections_InDirectMode()
    {
        // Act
        using var cosmosClient = AzureCosmosClientFactory.FromConnectionString(OfflineConnectionString);

        // Assert
        cosmosClient.ClientOptions.ConnectionMode.ShouldBe(ConnectionMode.Direct);
        cosmosClient.ClientOptions.IdleTcpConnectionTimeout.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void FromConnectionString_ShouldNotSetAnIdleTimeout_InGatewayMode()
    {
        // Act: gateway mode rejects the direct-mode setting
        using var cosmosClient = AzureCosmosClientFactory.FromConnectionString(OfflineConnectionString, true);

        // Assert
        cosmosClient.ClientOptions.ConnectionMode.ShouldBe(ConnectionMode.Gateway);
        cosmosClient.ClientOptions.IdleTcpConnectionTimeout.ShouldBeNull();
    }

    [Fact]
    public void FromConnectionString_ShouldApplyTheCallersOptionsLast()
    {
        // Act
        using var cosmosClient = AzureCosmosClientFactory.FromConnectionString(
            OfflineConnectionString,
            options =>
            {
                options.IdleTcpConnectionTimeout = TimeSpan.FromMinutes(30);
                options.RequestTimeout = TimeSpan.FromSeconds(20);
            },
            applicationName: "test-app-name");

        // Assert
        cosmosClient.ClientOptions.IdleTcpConnectionTimeout.ShouldBe(TimeSpan.FromMinutes(30));
        cosmosClient.ClientOptions.RequestTimeout.ShouldBe(TimeSpan.FromSeconds(20));
        cosmosClient.ClientOptions.ApplicationName.ShouldBe("test-app-name");
        cosmosClient.ClientOptions.Serializer.ShouldBeOfType<CosmosEntitySerializer>();
    }

    [Fact]
    public void CosmosDatabaseClientFactory_ShouldPassTheCallersOptionsToItsClient()
    {
        // Arrange
        CosmosClientOptions? seen = null;

        // Act
        var factory = new CosmosDatabaseClientFactory(
            OfflineConnectionString,
            TestingConstants.DatabaseName,
            options => seen = options);

        // Assert
        factory.ShouldNotBeNull();
        seen.ShouldNotBeNull();
        seen.IdleTcpConnectionTimeout.ShouldBe(AzureCosmosClientFactory.DefaultIdleTcpConnectionTimeout);
        seen.ApplicationName.ShouldBe(TestingConstants.DatabaseName);
    }

    [Fact]
    public void FromConnectionString_ShouldLetTheCallerSwitchToGatewayMode()
    {
        // Act: the caller only picks the transport and knows nothing of the direct-mode default
        using var cosmosClient = AzureCosmosClientFactory.FromConnectionString(
            OfflineConnectionString,
            options => options.ConnectionMode = ConnectionMode.Gateway);

        // Assert
        cosmosClient.ClientOptions.ConnectionMode.ShouldBe(ConnectionMode.Gateway);
        cosmosClient.ClientOptions.IdleTcpConnectionTimeout.ShouldBeNull();
    }
}
