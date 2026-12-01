# Compulsory Assignment 2 - System Integration

## Intro
This document describes the implementation and design decisions for the tasks from week 43 - 47 of the System Integration course.
The assignment builds on our exiisting Notification Service, which is part of the Bizcord architecture.

For each task we describe our design decisions, implementation and how the functionality can be verified.

## Task 1: Week 43 - API Gateway
### Routing configuration
We use Ocelot as an API Gateway to provide a centralized entry point for requests to our Notif Service. Instead of exposing Notif Service directly to clients, requests ar routed throught the API Gateway. This separates the public API from the internal microservice implementation and allows authentication and authorization to be handled at the gateway level.
The API Gateway communicates with the Notif Service through the shared Docker network bizcord-internal, using notification-service:8080 as the downstream destination. This allows the Notif Service to operate without exposing its HTTP port directly to the host.

### Authorization
We use the JWT Bearer authentication to authenticate incoming requests and role-based authorization to restrict access to specific endpoints. The API Gateway uses Ocelot's authentication config and RouteClaimsRequirement to restrict access based on the role claim contained in the JWT.
Authentication is configured in src/Program.cs, where the token's issuer, audience, lifetime and signature are validated. The Authorize attribute is applied to the notif controller, ensuring that its endpoints require authentication. The creation endpoint also requires the internal-service role. This provides an additional layer of security if the API Gateway is bypassed.
The member and admin role restrictions for the remaining REST operations are enforced at the gateway level.

### Running and verifying the implementation
The Notif Service and API Gateway must be running anf connected to the shared Docker network. The API Gateway is maintained in a separate repository. Its rounting config and the required security setup are described in the [East/West Security and HashiCorp Vault documentation](east_west_and_hashicopr_docs.md)
The implementation can be verified by sending requeststhrough the API Gateway using JWTs with different roles.
The checks verify that requests are routed correctly and that access is restricted according to the configured authorization requirements.


## Task 2: Week 44 - Reliability
### Identification of failure points
We analyzed our Notif Service to identify potential failure points that could affect its reliability and communication with other microservices. The analysis can be found in [failure points](failure-points.md)
We selected duplicate message processing as the failure point to mitigate. 

### Implementation of reliability measures
To prevent duplicate notifs, we implemented idempotent message processing in MessagePostedHandler.
A HashSetGuid is used to keep track of previously processed message IDs. When a message is received, the handler checks whether its ID has already been processed. If the ID is already present in the collection, the message is ignored. 

A SemaphoreSLim is used to prevent concurrent processing within the same handler instance, ensuring that two identical messages cannot simultaneously pass the duplicate check. 

We implemented this reliability measure in the application layer because duplicate message processing is directly related to the behavior of the event handler.
We also use a RabbitMQ health check in our Docker Compose config. The Notif Service waits for RabbitMQ to become healthy beofre starting, reducing the risk of connection failures during startup.

### Running and verifying the implementation
An automated test implemented to verify that receiving the same message twice doesn't result in duplicate notifs. To run the test, execute the following command from the repository root: dotnet test tests/tests.csproj --filter FullyQualifiedName~HandleAsync_WhenSameMessageReceivedTwice_CreatesOnlyOneNotification

The expected result is a passing test, confirming that duplicate messages are ignored within the same handler instance.

## Task 3: Week 45 - security
[Documentation](east_west_and_hashicorp_docs.md)

## Task 4: Week 46 - data management
### Saga workflow scenraio
We selected workspace deletion as our Saga workflow scenario. 
Since each microservice is responsible for its own data and operations, a traditional db transaction can't be used to guarantee consistency across the entire system. Instead, we use the Saga pattern to divide the workflow into a sequence of individual transactions. If one of these transactions fails, compensating transactions are initiated to undo previous operations where possible.

Not all operations can be fully reversed. For example permanently deleted files can't automatically be recovered, and terminated calls can't be resumed automatically. Therefore the Saga distinguishes between operations that can be compensated and operations that require manual intervention.

### Implementation of the Saga pattern
We chose an orchestration-based Saga rather than a choreography-based Saga. With orchestration, a central component is responsible for coordinating the workflow, maintaining its state and determining which operation should be executed next. 
We chose this approach because the workspace deletion scenario involves multiple dependent operations, several failure scenarios and compensating transactions. Centralizing the coordination makes the workflow easier to understand, maintain and test. 
Although the assignment describes implementing the Saga pattern using Rebus, we chose to build upon our exisitng EasyNetQ and RabbitMQ messaging infrastructure. By using our exisitng IMessageClient abstraction, we avoided introducing a second messaging framework and maintained consistency with the rest of our application.

The orchestrator and state repository are registered as singletons in src/Program,cs. The subscription component is registered as a hosted bacjground service. 

Each Saga is identified by a unique SagaId, which is included in the messages exchanged between the participating services.
The state is stored in a ConcurrentDictionary, allowing the orchestrator to retrieve and update individual Saga instances. The orchestrator also checks whether certain operations have already been processed to reduce the risk of duplicate processing.

### Succesful workflow
The Saga is initiated by receiving an IntiateWorkspaceDeletion message. The orchestrator then coordinates a sequence of commands and events. 
After the workspace members have been warned, the orchestrator waits for 60 seconds before initiating call termination. This gives members time to react to the workspace deletion warning. The Saga is only makred as successfully completed when both file purging and notif delivery have been completed, regardless of which completion event arrives first. 

### Failure handling and compensation
If a participating microservice reports a failure, the orchestrator marks the Saga as failed and initiates compensating transactions based on its current state. The orchestartor waits for the result of each compensating transaction before initiating the next one. 
If a compensating transaction fails, the error is recorded, and the orchestrator continues with the remaining compensating transactions rather than abandoning the entire compensation process.

### Running ang verifying the implementation
Automated tests were implemented to verify both successful and unsuccessful Saga workflows.
The test use SagaTestMessageClient to capture published messages and simulate communication with participating microservices without requiring a running RabbitMQ instance.
To execute all Saga tests, run the following command from the repository root: dotnet test tests/tests.csproj --filter FullyQualifiedName~WorkspaceDeletionSagaTests

Each test takes approx. 60 seconds or more to complete because the orchestrator includes the actual 60-second waiting period after warning workspace members. 

## Task 5: Week 7 - logging sidecar and GrpahQL
### Logging sidecar
We implemented the sidecar pattern using Fluentd to separate log collection and forwarding from the Notif Service. The Sidecar pattern allows supporting functionality to run alongside the main application without being directly integrated into its business logic.
Instead of implementing log collection and forwarding within the Notif Service, we introduced a separate Fluentd container responsible for collecting and processing container logs.

### Implemtation
The Notif Service uses Docker's json-file logging driver, which stores container logs in JSON format. Fluentd runs in a separate container using the fluent/fluentd:v1.18-debian-1 image. The Docker container log directory is mounted into the Flunetd container with read-only access, Fluentd monitors the JSON log files using its tail input plugin. Flunetd parses the JSON log entries and forwards them to its standard output. 

### Running and verifying the implementation
Before starting the containers, ensure that the shared Docker network exists and that Vault is initialized, unsealed and accessible, as described in task 3.
Strat the containers from the repository root: docker compose up -d --builf

Verify that the containers are running: doker compose ps

Inspect the Notif Service logs: docker logs notification-service

Inspect the logs collected by Fluentd: docker logs fluentd

To monitor incoming logs continuously, run: docker logs -f fluentd

Generate activity in the Notif Service by sending requests or interacting with its messaging functionality. The expected result is that log entries generated by the Notif Service appear in Fleuntd output when the application produces new logs. 
This demonstrates that log collection is handled independently of the Notif Service.

### GraphQL
We implemented a GraphQL presentation layer using HoyChocolate to provi an alernative to the existing REST API. Unlike REST, where endpoints return predefined response structures, GraphQL allows clients to specify wich fields they want to retrieve. 
We chose to introduce GraphQL alongside the existing REST API rather than replacing it. This maintains compatibility with exisitng clinets while providing an extra way to interact with the Notif Service.
Both presentation layers reuse the exisitng INotificationService abstraction, ensuring that busines logic is not duplicated.

### Authorization
The GrapQL presentation layer follows the existing service-level REST authorization rules. This ensures that introducing an alternative presentation layer doesn't bypass the existing service-level authentication and authorization requirements. 

### Running and verifying the implementation
Start the Notif Service using Docker Compose, ensuring that Vault is available and the required enviroment variables are configured.
The GraphQL endpoint is available internally at: http://notification-service:8080/graphql
Since the Notif Service doesn't expose a port directly to the host, verification must be performed from within the shared Docker network or thorugh an appropriately configured API Gateway route. 
