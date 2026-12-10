using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProjectX.Application.Common.Extensions;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;

namespace ProjectX.Application.CharacterSettings.Commands.UpdateCharacterSettings;

public record UpdateCharacterSettingsCommand(
    int CharacterId, LanguageEnum? Language = null, InventoryItemEnum[]? ActionBars = null, GameplayPreferences? GameplayPreferences = null)
    : IRequest<CharacterSettingsDto>
{
    public override string ToString() => $"{nameof(UpdateCharacterSettingsCommand)} {{ CharacterId = {CharacterId}, Language = {Language} }}";
}

public class UpdateCharacterSettingsCommandHandler(
    IApplicationDbContext context, ICurrentUserService currentUser, ILogger<UpdateCharacterSettingsCommandHandler> logger)
    : IRequestHandler<UpdateCharacterSettingsCommand, CharacterSettingsDto>
{
    public async Task<CharacterSettingsDto> Handle(UpdateCharacterSettingsCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.GetId();

        await context.Characters
            .Where(x => x.Id == request.CharacterId)
            .Where(x => x.ApplicationUserId == userId)
            .SingleOrNotFoundAsync("character", cancellationToken);

        var settings = await context.CharacterSettings
            .Where(x => x.CharacterId == request.CharacterId)
            .SingleOrDefaultAsync(cancellationToken);

        if (settings == null)
        {
            settings = new Domain.Entities.CharacterSettings { CharacterId = request.CharacterId };
            settings.Update(request.Language ?? currentUser.Language, request.ActionBars ?? settings.ActionBars);

            context.CharacterSettings.Add(settings);
        }
        else if (request.ActionBars is { } actionBars)
        {
            settings.Update(request.Language ?? settings.Language, actionBars);
        }
        else if (request.Language is { } selectedLanguage)
        {
            settings.UpdateLanguage(selectedLanguage);
        }

        if (request.GameplayPreferences is { } preferences)
        {
            settings.UpdateGameplayPreferences(preferences);
        }

        await context.SaveChangesAsync(cancellationToken);

        logger.LogDebug("Character settings saved. CharacterId: {CharacterId}, Language: {Language}, UpdatedActionBars: {UpdatedActionBars}, UpdatedGameplayPreferences: {UpdatedGameplayPreferences}",
            request.CharacterId, settings.Language, request.ActionBars != null, request.GameplayPreferences != null);

        return new CharacterSettingsDto
        {
            CharacterId = settings.CharacterId,
            Language = settings.Language,
            ActionBars = settings.ActionBars.ToArray(),
            GameplayPreferences = settings.GameplayPreferences
        };
    }
}
