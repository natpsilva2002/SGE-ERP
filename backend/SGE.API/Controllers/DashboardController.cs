using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGE.Application.DTOs.Dashboard;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Application.Interfaces.Repositories.Dashboard;
using SGE.Application.Interfaces.Services.Authentication;

namespace SGE.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly IDashboardRepository _repository;
    private readonly ICurrentUserService _currentUserService;

    public DashboardController(
        IDashboardRepository repository,
        ICurrentUserService currentUserService,
        IWorkflowRepository workflow)
    {
        _repository = repository;
        _currentUserService = currentUserService;
        _workflow = workflow;
    }

    private readonly IWorkflowRepository _workflow;

    [HttpGet]
    public async Task<DashboardDto> Get(CancellationToken cancellationToken)
    {
        var summary = await _repository.GetAsync(_currentUserService.Role);
        var returned = await _workflow.GetReturnsAsync(_currentUserService.UserId, cancellationToken);
        summary.Pending = returned.Concat(summary.Pending).ToArray();
        return summary;
    }
}
