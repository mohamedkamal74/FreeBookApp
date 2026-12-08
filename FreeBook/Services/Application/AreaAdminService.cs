using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Resources;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin areas screen: read-model assembly, create/update split
    /// so the controller only binds the form and reports the result.
    /// </summary>
    public sealed class AreaAdminService
    {
        private readonly IServiceRepository<AreaDto, AreaCommand> _areas;
        private readonly IServiceRepository<GovernorateDto, GovernorateCommand> _governorates;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private readonly IFlashMessageService _flash;

        public AreaAdminService(
            IServiceRepository<AreaDto, AreaCommand> areas,
            IServiceRepository<GovernorateDto, GovernorateCommand> governorates,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _areas = areas;
            _governorates = governorates;
            _localizer = localizer;
            _flash = flash;
        }

        public async Task<AreaViewModel> GetPageAsync()
        {
            var areasResult = await _areas.GetAllAsync();
            var govResult = await _governorates.GetAllAsync();
            return new AreaViewModel
            {
                Areas = areasResult.IsSuccess ? areasResult.Value ?? new List<AreaDto>() : new List<AreaDto>(),
                Governorates = govResult.IsSuccess ? govResult.Value ?? new List<GovernorateDto>() : new List<GovernorateDto>(),
                NewArea = new NewArea()
            };
        }

        public async Task<Result> DeleteAsync(Guid id)
        {
            var result = await _areas.DeleteAsync(id);
            if (result.IsSuccess)
                return Result.Success();

            return Result.Failure(result.Error?.Code ?? ErrorCodes.DeleteError, result.Error?.Message ?? "Delete failed");
        }

        public async Task SaveAsync(AreaViewModel model)
        {
            var isCreate = string.IsNullOrWhiteSpace(model.NewArea.AreaId) || model.NewArea.AreaId == Guid.Empty.ToString();

            if (isCreate)
            {
                var command = new AreaCommand
                {
                    Name = model.NewArea.Name,
                    GovernorateId = model.NewArea.GovernorateId
                };
                var saveResult = await _areas.SaveAsync(command);

                if (saveResult.IsSuccess)
                    _flash.Success(Text("lbSave"), Text("lbMsgSavedOk"));
                else
                    _flash.Error(Text("lbNotSave"), Text("lbMsgNotSavedOk"));
            }
            else
            {
                var existingResult = await _areas.FindByIdAsync(Guid.Parse(model.NewArea.AreaId));
                if (existingResult.IsSuccess && existingResult.Value is not null)
                {
                    var command = new AreaCommand
                    {
                        Name = model.NewArea.Name,
                        GovernorateId = model.NewArea.GovernorateId
                    };
                    var saveResult = await _areas.SaveAsync(command, existingResult.Value.Id);

                    if (saveResult.IsSuccess)
                        _flash.Success(Text("lbUpdate"), Text("lbMsgUpdatedOk"));
                    else
                        _flash.Error(Text("lbNotUpdate"), Text("lbMsgNotUpdatedOk"));
                }
            }
        }

        private string Text(string key) => _localizer[key].Value;
    }
}
