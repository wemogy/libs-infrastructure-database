using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Wemogy.Infrastructure.Database.Cosmos.Serialization;

namespace Wemogy.Infrastructure.Database.Cosmos.Factories
{
    /// <summary>
    /// This factory creates a plain CosmosClient from the .NET SDK.
    /// </summary>
    public static class AzureCosmosClientFactory
    {
        /// <summary>
        ///     How long a direct-mode connection may stay unused before the client closes it.
        ///     Ten minutes is the smallest value the SDK accepts.
        /// </summary>
        public static readonly TimeSpan DefaultIdleTcpConnectionTimeout = TimeSpan.FromMinutes(10);

        /// <summary>
        ///     Creates a CosmosClient with out default CosmosClientOptions like camel case
        /// </summary>
        /// <param name="connectionString">The connection string</param>
        /// <param name="insecureDevelopmentMode">
        ///     Skips Certificate checks and uses ConnectionMode.Gateway to enable communication
        ///     with test databases like the CosmosDb Emulator
        /// </param>
        /// <param name="containers">
        ///     The list of pairs of Database and Container, which should identify which is/are the container/s your current application will commonly interact with during its lifetime.
        ///     This could be all or a subset of the containers in your Cosmos DB account. Set this to improve Cosmos DB initialization performance.
        /// </param>
        /// <param name="applicationName">The name of application using Azure Monitor or Diagnostics Logs.</param>
        /// <returns>A CosmosClient instance</returns>
        public static CosmosClient FromConnectionString(string connectionString, bool insecureDevelopmentMode = false, List<(string, string)>? containers = null, string? applicationName = null)
        {
            return FromConnectionString(connectionString, _ => { }, insecureDevelopmentMode, containers, applicationName);
        }

        /// <summary>
        ///     Creates a CosmosClient with our default CosmosClientOptions and lets the caller adjust them
        /// </summary>
        /// <param name="connectionString">The connection string</param>
        /// <param name="configureOptions">
        ///     Runs last on the options this factory built, so it can set or replace any of them
        ///     (for example <see cref="CosmosClientOptions.IdleTcpConnectionTimeout"/> or the serializer).
        /// </param>
        /// <param name="insecureDevelopmentMode">
        ///     Skips Certificate checks and uses ConnectionMode.Gateway to enable communication
        ///     with test databases like the CosmosDb Emulator
        /// </param>
        /// <param name="containers">
        ///     The list of pairs of Database and Container, which should identify which is/are the container/s your current application will commonly interact with during its lifetime.
        ///     This could be all or a subset of the containers in your Cosmos DB account. Set this to improve Cosmos DB initialization performance.
        /// </param>
        /// <param name="applicationName">The name of application using Azure Monitor or Diagnostics Logs.</param>
        /// <returns>A CosmosClient instance</returns>
        public static CosmosClient FromConnectionString(string connectionString, Action<CosmosClientOptions> configureOptions, bool insecureDevelopmentMode = false, List<(string, string)>? containers = null, string? applicationName = null)
        {
            var options = CreateOptions(insecureDevelopmentMode, applicationName);
            configureOptions(options);

            // A caller that switched to gateway mode still carries the direct-mode default set by
            // CreateOptions, which the SDK rejects there. Drop it, so picking the transport is enough.
            if (options.ConnectionMode == ConnectionMode.Gateway
                && options.IdleTcpConnectionTimeout == DefaultIdleTcpConnectionTimeout)
            {
                options.IdleTcpConnectionTimeout = null;
            }

            if (containers == null)
            {
                return new CosmosClient(connectionString, options);
            }

            var task = Task.Run(() => CosmosClient.CreateAndInitializeAsync(connectionString, containers, options));

            return task.Result;
        }

        /// <summary>
        ///     The options every client of this factory starts from.
        /// </summary>
        /// <param name="insecureDevelopmentMode">
        ///     Skips Certificate checks and uses ConnectionMode.Gateway to enable communication
        ///     with test databases like the CosmosDb Emulator
        /// </param>
        /// <param name="applicationName">The name of application using Azure Monitor or Diagnostics Logs.</param>
        /// <returns>The options, free to be changed before a client is created from them</returns>
        public static CosmosClientOptions CreateOptions(bool insecureDevelopmentMode = false, string? applicationName = null)
        {
            var options = new CosmosClientOptions
            {
                // custom serializer keeps the previous camelCase + ignore-null behavior and
                // additionally applies the [ETag] serialization rules. SerializerOptions and
                // Serializer are mutually exclusive, so the naming policy moves into the serializer.
                Serializer = new CosmosEntitySerializer(),
            };

            // the SDK rejects a null or empty application name
            if (!string.IsNullOrEmpty(applicationName))
            {
                options.ApplicationName = applicationName;
            }

            if (insecureDevelopmentMode)
            {
                options.ConnectionMode = ConnectionMode.Gateway;
                options.HttpClientFactory = () =>
                {
                    HttpMessageHandler httpMessageHandler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback = (req, cert, chain, errors) => true
                    };
                    return new HttpClient(httpMessageHandler);
                };
            }
            else
            {
                // The SDK default keeps an idle direct-mode connection open forever. Azure drops such a
                // connection without telling the client, and the next request on it fails with
                // 408 ReceiveTimeout. Closing it first avoids that. Gateway mode has no such
                // connections and rejects the setting.
                options.IdleTcpConnectionTimeout = DefaultIdleTcpConnectionTimeout;
            }

            return options;
        }
    }
}
