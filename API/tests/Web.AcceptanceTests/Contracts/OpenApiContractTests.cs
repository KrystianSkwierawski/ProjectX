using System.Text.Json;
using ProjectX.Application.Hideouts;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;

namespace ProjectX.Web.AcceptanceTests.Contracts;

public class OpenApiContractTests
{
    [Theory]
    [InlineData("CharacterDto")]
    [InlineData("UpdateCharacterCommand")]
    public void Character_ExposesIndependentProfessionToolSlots(string schema)
    {
        using var specification = OpenSpecification();
        var properties = specification.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty(schema).GetProperty("properties");

        foreach (var slot in new[] { "fishingToolType", "herbalismToolType", "lumberjackToolType", "miningToolType" })
        {
            Assert.Contains("#/components/schemas/InventoryItemEnum", properties.GetProperty(slot).GetRawText());
        }
    }

    [Fact]
    public void Hideout_ExposesDefinitionAndPersistentTimestampsWithoutCallerCharacterId()
    {
        using var specification = OpenSpecification();
        var schemas = specification.RootElement.GetProperty("components").GetProperty("schemas");
        var hideout = schemas.GetProperty("HideoutDto").GetProperty("properties");
        var building = schemas.GetProperty("HideoutBuildingDto").GetProperty("properties");
        var command = schemas.GetProperty("AccessHideoutCommand").GetProperty("properties");

        Assert.True(building.TryGetProperty("requirement", out _));
        Assert.True(building.TryGetProperty("buildTime", out _));
        Assert.Equal("date-time", building.GetProperty("buildStartedAt").GetProperty("format").GetString());
        Assert.Equal("date-time", building.GetProperty("buildEndsAt").GetProperty("format").GetString());
        Assert.Contains("#/components/schemas/FarmStateDto", building.GetProperty("farm").GetRawText());
        Assert.Contains("#/components/schemas/FarmStateDto", building.GetProperty("resource").GetRawText());
        Assert.Contains("#/components/schemas/StashStateDto", building.GetProperty("stash").GetRawText());
        Assert.False(schemas.GetProperty("StashStateDto").GetProperty("properties").TryGetProperty("storage", out _));
        Assert.Contains("#/components/schemas/InventoryItemEnum", building.GetProperty("harvestItem").GetRawText());
        Assert.True(building.TryGetProperty("upgradeRequirement", out _));
        Assert.True(building.TryGetProperty("upgradeTime", out _));
        Assert.True(command.TryGetProperty("operation", out _));
        Assert.True(command.TryGetProperty("slot", out _));
        Assert.True(command.TryGetProperty("revision", out _));
        Assert.True(command.TryGetProperty("respawnInterval", out _));
        Assert.True(command.TryGetProperty("harvestExperience", out _));
        Assert.True(hideout.TryGetProperty("herbalismLevel", out _));
        Assert.True(hideout.TryGetProperty("miningLevel", out _));
        Assert.True(hideout.TryGetProperty("lumberjackLevel", out _));
        Assert.False(command.TryGetProperty("characterId", out _));
        Assert.False(building.TryGetProperty("status", out _));
    }

    [Fact]
    public void Hideout_ResourceSchemaAllowsEverySerializedField()
    {
        using var specification = OpenSpecification();
        var schema = specification.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("FarmStateDto");

        var response = new FarmStateDto
        {
            Level = 1,
            UpgradeEndsAt = DateTimeOffset.UnixEpoch.AddMinutes(1),
            Revision = 3,
            Slots = [new FarmSlot { Ready = InventoryItemEnum.Chamomile }, new FarmSlot()],
            Capacity = 2
        };

        var payload = JsonSerializer.SerializeToElement(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var properties = schema.GetProperty("properties");
        var propertyNames = payload.EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.False(schema.TryGetProperty("allOf", out _));
        Assert.Equal(["capacity", "level", "revision", "slots", "upgradeEndsAt"], propertyNames);
        Assert.All(propertyNames, name => Assert.True(properties.TryGetProperty(name, out _)));
    }

    [Theory]
    [InlineData("SaveCharacterTransformCommand")]
    [InlineData("CharacterTransformDto")]
    public void CharacterTransform_ContainsResumableScene(string schema)
    {
        using var specification = OpenSpecification();

        var properties = specification.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty(schema).GetProperty("properties");

        Assert.Equal("string", properties.GetProperty("sceneName").GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("get")]
    [InlineData("post")]
    public void CharacterSettingsEndpoint_ExposesOwnedClientSettings(string method)
    {
        using var specification = OpenSpecification();
        var operation = GetOperation(specification.RootElement, "/api/CharacterSettings", method);
        Assert.True(operation.GetProperty("responses").TryGetProperty("200", out _));
        Assert.True(operation.GetProperty("responses").TryGetProperty("404", out _));
        Assert.DoesNotContain(GetParameters(operation), x => x.GetProperty("name").GetString() == "PlayerSessionId");
        var properties = specification.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("CharacterSettingsDto").GetProperty("properties");
        Assert.True(properties.TryGetProperty("characterId", out _));
        Assert.True(properties.TryGetProperty("language", out _));
        Assert.Equal("array", properties.GetProperty("actionBars").GetProperty("type").GetString());
        Assert.Contains("#/components/schemas/GameplayPreferences", properties.GetProperty("gameplayPreferences").GetRawText());
    }

    [Fact]
    public void CharacterSettings_ExposesAnOptionalGameplayPreferencesPayload()
    {
        using var specification = OpenSpecification();

        var schemas = specification.RootElement.GetProperty("components").GetProperty("schemas");
        var command = schemas.GetProperty("UpdateCharacterSettingsCommand").GetProperty("properties");
        var update = command.GetProperty("gameplayPreferences");
        var preferences = schemas.GetProperty("GameplayPreferences").GetProperty("properties");

        Assert.Contains("#/components/schemas/GameplayPreferences", update.GetRawText());
        Assert.True(update.GetProperty("nullable").GetBoolean());
        Assert.True(command.GetProperty("language").GetProperty("nullable").GetBoolean());
        Assert.True(command.GetProperty("actionBars").GetProperty("nullable").GetBoolean());
        Assert.Equal("string", preferences.GetProperty("autoRunKey").GetProperty("type").GetString());
        Assert.Equal("string", preferences.GetProperty("moveForwardKey").GetProperty("type").GetString());
        Assert.Equal("string", preferences.GetProperty("cameraOrbitKey").GetProperty("type").GetString());
        Assert.Equal("string", preferences.GetProperty("actionBarKeys").GetProperty("items").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("mouseSensitivity").GetProperty("type").GetString());
        Assert.Equal("boolean", preferences.GetProperty("invertMouseY").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("masterVolume").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("musicVolume").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("effectsVolume").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("voiceVolume").GetProperty("type").GetString());
        Assert.Equal("boolean", preferences.GetProperty("vSync").GetProperty("type").GetString());
        Assert.Equal("integer", preferences.GetProperty("frameRateLimit").GetProperty("type").GetString());

        var narrationLanguage = preferences.GetProperty("narrationLanguage");

        Assert.True(narrationLanguage.GetProperty("nullable").GetBoolean());
        Assert.Contains("#/components/schemas/LanguageEnum", narrationLanguage.GetRawText());
        Assert.Equal("integer", preferences.GetProperty("textScalePercent").GetProperty("type").GetString());
    }

    private static readonly HashSet<string> HttpMethods =
    [
        "delete",
        "get",
        "patch",
        "post",
        "put"
    ];

    [Theory]
    [InlineData("200")]
    [InlineData("400")]
    [InlineData("401")]
    [InlineData("429")]
    public void LoginEndpoint_ContainsExpectedResponse(string statusCode)
    {
        using var specification = OpenSpecification();

        Assert.True(GetOperation(specification.RootElement, "/api/ApplicationUsers", "post")
            .GetProperty("responses")
            .TryGetProperty(statusCode, out _));
    }

    [Theory]
    [InlineData("200")]
    [InlineData("400")]
    [InlineData("404")]
    [InlineData("429")]
    public void GameSessionTicketEndpoint_ContainsExpectedResponse(string statusCode)
    {
        using var specification = OpenSpecification();

        Assert.True(GetOperation(specification.RootElement, "/api/GameSessions/Ticket", "post")
            .GetProperty("responses")
            .TryGetProperty(statusCode, out _));
    }

    [Fact]
    public void ServerPlayerSessionEndpoints_RequirePlayerSessionIdHeader()
    {
        using var specification = OpenSpecification();

        var expectedEndpoints = new HashSet<(string Path, string Method)>
        {
            ("/api/CharacterExperiences", "POST"),
            ("/api/CharacterInventories", "POST"),
            ("/api/CharacterStashes", "POST"),
            ("/api/Hideouts", "POST"),
            ("/api/CharacterInventories/Trade", "POST"),
            ("/api/CharacterQuests/Accept", "POST"),
            ("/api/CharacterQuests/Progress", "POST"),
            ("/api/CharacterQuests/CheckProgress", "POST"),
            ("/api/CharacterQuests/Complete", "POST"),
            ("/api/CharacterQuests/Abandon", "POST"),
            ("/api/Characters/Current", "GET"),
            ("/api/Characters", "POST"),
            ("/api/CharacterTransforms", "POST"),
            ("/api/Friends", "GET"),
            ("/api/Friends/Invitations", "POST"),
            ("/api/Friends/Invitations/Respond", "POST"),
            ("/api/Friends/{characterId}", "DELETE"),
            ("/api/Friends/{characterId}/WhisperAuthorization", "GET")
        };

        var operationsWithPlayerSessionHeader = GetOperations(specification.RootElement)
            .Select(operation => new
            {
                Operation = operation,
                Header = GetParameters(operation.Operation)
                    .SingleOrDefault(parameter =>
                        parameter.GetProperty("in").GetString() == "header"
                        && parameter.GetProperty("name").GetString() == "PlayerSessionId")
            })
            .Where(x => x.Header.ValueKind != JsonValueKind.Undefined)
            .ToArray();

        Assert.Equal(expectedEndpoints.Count, operationsWithPlayerSessionHeader.Length);
        Assert.True(expectedEndpoints.SetEquals(operationsWithPlayerSessionHeader.Select(x =>
            (x.Operation.Path, x.Operation.Method))));

        foreach (var operationWithHeader in operationsWithPlayerSessionHeader)
        {
            Assert.True(operationWithHeader.Header.GetProperty("required").GetBoolean());
            Assert.Equal("string", operationWithHeader.Header.GetProperty("schema").GetProperty("type").GetString());
        }
    }

    [Fact]
    public void InventoryUpdate_ExposesOptionalAtomicCharacterUpdate()
    {
        using var specification = OpenSpecification();
        var schema = specification.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("UpdateCharacterInventoryCommand");
        var update = schema.GetProperty("properties").GetProperty("characterUpdate");

        Assert.Contains("#/components/schemas/UpdateCharacterCommand", update.GetRawText());
        Assert.True(update.GetProperty("nullable").GetBoolean());
    }

    [Theory]
    [InlineData("AddCharacterExperienceCommand")]
    [InlineData("UpdateCharacterInventoryCommand")]
    [InlineData("TradeCharacterInventoriesCommand")]
    [InlineData("AcceptCharacterQuestCommand")]
    [InlineData("AddCharacterQuestProgressCommand")]
    [InlineData("CheckCharacterQuestProgressCommand")]
    [InlineData("CompleteCharacterQuestCommand")]
    [InlineData("AbandonCharacterQuestCommand")]
    [InlineData("UpdateCharacterCommand")]
    [InlineData("SaveCharacterTransformCommand")]
    public void ServerPlayerSessionCommand_DoesNotExposeCharacterId(string schemaName)
    {
        using var specification = OpenSpecification();

        var properties = specification.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty(schemaName)
            .GetProperty("properties");

        Assert.False(properties.TryGetProperty("characterId", out _));
    }

    [Fact]
    public void Endpoints_HaveStableNamesAndConciseDescriptions()
    {
        using var specification = OpenSpecification();

        var operations = GetOperations(specification.RootElement).ToArray();

        Assert.Equal(35, operations.Length);

        foreach (var (path, method, operation) in operations)
        {
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("operationId").GetString()), $"{method} {path} has no operationId.");
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()), $"{method} {path} has no summary.");
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("description").GetString()), $"{method} {path} has no description.");
        }

        var expectedOperationIds = new HashSet<string>
        {
            "AcceptCharacterQuest",
            "AbandonCharacterQuest",
            "AccessCharacterStash",
            "AccessHideout",
            "AddCharacterExperience",
            "AddCharacterQuestProgress",
            "AuthorizeWhisper",
            "CheckCharacterQuestProgress",
            "CompleteCharacterQuest",
            "GetCharacter",
            "GetCharacters",
            "GetCharacterInventory",
            "GetCharacterSettings",
            "GetCharacterQuests",
            "GetCharacterTransform",
            "GetCraftingRecipes",
            "GetFriendList",
            "GetQuest",
            "GetQuests",
            "CreateTicketAsync",
            "HeartbeatAsync",
            "LoginAsync",
            "RedeemTicketAsync",
            "RegisterAsync",
            "RefreshSessionAsync",
            "RemoveFriend",
            "ResolveCharacterInventoryTrade",
            "RevokePlayerAsync",
            "RespondFriendInvitation",
            "SaveCharacterTransform",
            "SendFriendInvitation",
            "TradeCharacterInventories",
            "UpdateCharacter",
            "UpdateCharacterInventory",
            "UpdateCharacterSettings"
        };

        Assert.True(expectedOperationIds.SetEquals(operations.Select(operation =>
            operation.Operation.GetProperty("operationId").GetString()!)));
    }

    [Fact]
    public void AuthenticationContract_UsesBearerJwtAndKeepsLoginAnonymous()
    {
        using var specification = OpenSpecification();

        var root = specification.RootElement;
        var jwt = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("JWT");

        Assert.Equal("http", jwt.GetProperty("type").GetString());
        Assert.Equal("bearer", jwt.GetProperty("scheme").GetString());
        Assert.Equal("JWT", jwt.GetProperty("bearerFormat").GetString());
        Assert.False(root.TryGetProperty("security", out _));

        var operations = GetOperations(root).ToArray();
        var login = Assert.Single(operations, operation => operation.Path == "/api/ApplicationUsers");

        Assert.False(login.Operation.TryGetProperty("security", out _));

        foreach (var operation in operations.Where(operation => operation.Path != "/api/ApplicationUsers"))
        {
            Assert.True(operation.Operation.TryGetProperty("security", out _), $"{operation.Method} {operation.Path} has no JWT requirement.");

            var responses = operation.Operation.GetProperty("responses");
            Assert.True(responses.TryGetProperty("401", out _), $"{operation.Method} {operation.Path} has no 401 response.");
            Assert.True(responses.TryGetProperty("403", out _), $"{operation.Method} {operation.Path} has no 403 response.");
        }
    }

    [Fact]
    public void Schemas_ExposeRequiredLoginFieldsAndCurrentContractNames()
    {
        using var specification = OpenSpecification();

        var schemas = specification.RootElement.GetProperty("components").GetProperty("schemas");
        var loginRequired = schemas
            .GetProperty("LoginApplicationUserCommand")
            .GetProperty("required")
            .EnumerateArray()
            .Select(value => value.GetString())
            .ToArray();

        Assert.Contains("userName", loginRequired);
        Assert.Contains("password", loginRequired);

        var progressProperties = schemas.GetProperty("AddCharacterQuestProgressCommand").GetProperty("properties");
        Assert.True(progressProperties.TryGetProperty("progress", out _));
        Assert.False(progressProperties.TryGetProperty("progres", out _));
        Assert.True(progressProperties.TryGetProperty("requirementId", out _));

        var questProperties = schemas.GetProperty("QuestDto").GetProperty("properties");
        Assert.True(questProperties.TryGetProperty("requirements", out _));
        Assert.True(questProperties.TryGetProperty("itemRewards", out _));
        Assert.False(questProperties.TryGetProperty("gameObjectName", out _));
        Assert.False(questProperties.TryGetProperty("requirement", out _));

        var characterQuestProperties = schemas.GetProperty("CharacterQuestDto").GetProperty("properties");
        Assert.True(characterQuestProperties.TryGetProperty("objectiveProgress", out _));


        Assert.True(schemas.TryGetProperty("SaveCharacterTransformCommand", out _));
        Assert.False(schemas.TryGetProperty("SaveTransformTransformCommand", out _));
    }

    private static JsonElement GetOperation(JsonElement root, string path, string method)
    {
        return root
            .GetProperty("paths")
            .GetProperty(path)
            .GetProperty(method);
    }

    private static JsonDocument OpenSpecification()
    {
        var specificationPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..",
            "..",
            "..",
            "..",
            "..",
            "src",
            "API",
            "wwwroot",
            "api",
            "specification.json"));

        return JsonDocument.Parse(File.ReadAllText(specificationPath));
    }

    private static IEnumerable<(string Path, string Method, JsonElement Operation)> GetOperations(JsonElement root)
    {
        foreach (var path in root.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                if (HttpMethods.Contains(method.Name))
                {
                    yield return (path.Name, method.Name.ToUpperInvariant(), method.Value);
                }
            }
        }
    }

    private static IEnumerable<JsonElement> GetParameters(JsonElement operation)
    {
        return operation.TryGetProperty("parameters", out var parameters)
            ? parameters.EnumerateArray()
            : [];
    }
}
