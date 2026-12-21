using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Audit;
using Santechture.Modules.Audit.Entities;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Entities;
using Santechture.Modules.Workflow.Seeding;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class WorkflowTests(ApiFixture fixture)
{
    private static readonly string[] ApproverPermissions = ["workflow.task.read", "workflow.task.act"];

    [Fact]
    public async Task Sample_definition_flow_enforces_maker_checker_and_dispatches_outbox()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        var requester = await TestApi.CreateUserAsync(fixture, ApproverPermissions, fullName: "Workflow Requester");
        var approver = await TestApi.CreateUserAsync(fixture, ApproverPermissions, fullName: "Workflow Approver");
        try
        {
            var requesterToken = (await TestApi.LoginAsync(fixture, requester.Email)).AccessToken;
            var approverToken = (await TestApi.LoginAsync(fixture, approver.Email)).AccessToken;

            var definitionsResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/workflow-definitions", admin.AccessToken);
            definitionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var definitions = (await definitionsResponse.Content.ReadFromJsonAsync<List<WorkflowDefinitionResponse>>())!;
            definitions.Should().Contain(d =>
                d.Name == WorkflowSeedContributor.SampleDefinitionName
                && d.Version == 1
                && d.IsActive
                && d.Steps.Any(s => s.Id == "approval" && s.ApproverPermission == "workflow.task.act"));

            var submitResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-instances",
                requesterToken,
                new { title = "Demo purchase request", payload = new { amount = 500 } });
            submitResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var instance = (await submitResponse.Content.ReadFromJsonAsync<WorkflowInstanceResponse>())!;
            instance.Status.Should().Be("pending");
            instance.DocumentNo.Should().MatchRegex(@"^WF-\d{4}-\d{6}$");
            instance.RequestedByEmail.Should().Be(requester.Email);
            instance.Tasks.Should().ContainSingle();
            var task = instance.Tasks[0];
            task.StepId.Should().Be("approval");
            task.Status.Should().Be("open");

            var selfApproval = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{task.Id}/approve",
                requesterToken,
                new { reason = "approving myself" });
            selfApproval.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(selfApproval), ErrorCodes.DutyConflict, 403);

            var inboxResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/approvals?assignee=me", approverToken);
            inboxResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var inbox = (await inboxResponse.Content.ReadFromJsonAsync<List<WorkflowTaskResponse>>())!;
            inbox.Should().ContainSingle(t => t.Id == task.Id && t.InstanceId == instance.Id && t.RequestedByEmail == requester.Email);

            var approveResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{task.Id}/approve",
                approverToken,
                new { reason = "Looks good" });
            approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var instanceResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/workflow-instances/{instance.Id}", approverToken);
            instanceResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var completed = (await instanceResponse.Content.ReadFromJsonAsync<WorkflowInstanceResponse>())!;
            completed.Status.Should().Be("approved");
            completed.CompletedAt.Should().NotBeNull();
            completed.Tasks.Should().ContainSingle();
            completed.Tasks[0].Status.Should().Be("approved");
            completed.Tasks[0].ActedByEmail.Should().Be(approver.Email);
            completed.Tasks[0].Reason.Should().Be("Looks good");

            var repeat = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{task.Id}/approve",
                approverToken,
                new { reason = "again" });
            repeat.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(repeat), ErrorCodes.ValidationFailed, 400);

            var secondSubmit = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-instances",
                requesterToken,
                new { title = "Second request", payload = new { amount = 750 } });
            var secondInstance = (await secondSubmit.Content.ReadFromJsonAsync<WorkflowInstanceResponse>())!;
            secondInstance.DocumentNo.Should().NotBe(instance.DocumentNo);
            SequenceNumber(secondInstance.DocumentNo).Should().Be(SequenceNumber(instance.DocumentNo) + 1);

            var (pendingTypes, dispatched) = await fixture.WithDbAsync(async (db, services) =>
            {
                var instanceId = instance.Id.ToString();
                var pending = (await db.Set<OutboxMessage>().Where(m => m.Type.StartsWith("workflow.")).ToListAsync())
                    .Where(m => m.Payload.Contains(instanceId, StringComparison.Ordinal))
                    .ToList();
                var types = pending.Select(m => m.Type).ToList();
                var count = await services.GetRequiredService<OutboxDispatcher>().DispatchAsync();
                var processed = (await db.Set<OutboxMessage>().Where(m => m.Type.StartsWith("workflow.")).ToListAsync())
                    .Where(m => m.Payload.Contains(instanceId, StringComparison.Ordinal))
                    .ToList();
                processed.Should().OnlyContain(m => m.Status == "processed" && m.ProcessedAt != null);
                return (types, count);
            });
            pendingTypes.Should().Contain(["workflow.instance.submitted", "workflow.task.approved", "workflow.instance.approved"]);
            dispatched.Should().BeGreaterThanOrEqualTo(3);
        }
        finally
        {
            await DeleteInstancesByRequestersAsync(requester.Id);
            await TestApi.CleanupUserAsync(fixture, requester);
            await TestApi.CleanupUserAsync(fixture, approver);
            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Conditional_parallel_definitions_support_reject_and_return_rules()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        var requester = await TestApi.CreateUserAsync(fixture, ApproverPermissions);
        var approver = await TestApi.CreateUserAsync(fixture, ApproverPermissions);
        var definitionIds = new List<Guid>();
        try
        {
            var requesterToken = (await TestApi.LoginAsync(fixture, requester.Email)).AccessToken;
            var approverToken = (await TestApi.LoginAsync(fixture, approver.Email)).AccessToken;

            var emptySteps = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new { name = $"invalid-{Guid.NewGuid():N}", steps = Array.Empty<object>() });
            emptySteps.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(emptySteps), ErrorCodes.ValidationFailed, 400);

            var duplicateSteps = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new
                {
                    name = $"invalid-{Guid.NewGuid():N}",
                    steps = new object[]
                    {
                        new { id = "dup", name = "One", order = 1, approverPermission = "workflow.task.act", slaHours = 24 },
                        new { id = "dup", name = "Two", order = 2, approverPermission = "workflow.task.act", slaHours = 24 }
                    }
                });
            duplicateSteps.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var badOperator = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new
                {
                    name = $"invalid-{Guid.NewGuid():N}",
                    steps = new object[]
                    {
                        new
                        {
                            id = "bad",
                            name = "Bad",
                            order = 1,
                            approverPermission = "workflow.task.act",
                            slaHours = 24,
                            condition = new { field = "amount", @operator = "contains", value = "1" }
                        }
                    }
                });
            badOperator.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var definitionName = $"conditional-{Guid.NewGuid():N}";
            var createDefinition = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new
                {
                    name = definitionName,
                    steps = new object[]
                    {
                        new
                        {
                            id = "finance",
                            name = "Finance review",
                            order = 1,
                            approverPermission = "workflow.task.act",
                            slaHours = 24,
                            condition = new { field = "amount", @operator = "gte", value = "1000" }
                        },
                        new
                        {
                            id = "manager",
                            name = "Manager review",
                            order = 1,
                            approverPermission = "workflow.task.act",
                            slaHours = 24,
                            condition = new { field = "amount", @operator = "lt", value = "1000" }
                        },
                        new { id = "parallel-a", name = "Legal review", order = 2, approverPermission = "workflow.task.act", slaHours = 24 },
                        new { id = "parallel-b", name = "Compliance review", order = 2, approverPermission = "workflow.task.act", slaHours = 24 }
                    }
                });
            createDefinition.StatusCode.Should().Be(HttpStatusCode.OK);
            var definition = (await createDefinition.Content.ReadFromJsonAsync<WorkflowDefinitionResponse>())!;
            definitionIds.Add(definition.Id);
            definition.Version.Should().Be(1);
            definition.IsActive.Should().BeTrue();
            definition.Steps.Should().HaveCount(4);

            var high = await SubmitAsync(requesterToken, definitionName, "High value", 2500);
            high.Tasks.Should().ContainSingle(t => t.StepId == "finance" && t.Order == 1);

            (await ApproveAsync(approverToken, high.Tasks[0].Id)).StatusCode.Should().Be(HttpStatusCode.OK);
            var afterFinance = await GetInstanceAsync(requesterToken, high.Id);
            afterFinance.Status.Should().Be("pending");
            afterFinance.CurrentOrder.Should().Be(2);
            afterFinance.Tasks.Where(t => t.Status == "open").Select(t => t.StepId).Should().BeEquivalentTo(["parallel-a", "parallel-b"]);

            var parallelA = afterFinance.Tasks.Single(t => t.StepId == "parallel-a");
            var parallelB = afterFinance.Tasks.Single(t => t.StepId == "parallel-b");
            (await ApproveAsync(approverToken, parallelA.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await GetInstanceAsync(requesterToken, high.Id)).Status.Should().Be("pending");
            (await ApproveAsync(approverToken, parallelB.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
            var approvedHigh = await GetInstanceAsync(requesterToken, high.Id);
            approvedHigh.Status.Should().Be("approved");
            approvedHigh.CompletedAt.Should().NotBeNull();

            var low = await SubmitAsync(requesterToken, definitionName, "Low value", 250);
            low.Tasks.Should().ContainSingle(t => t.StepId == "manager");

            var rejectWithoutReason = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{low.Tasks[0].Id}/reject",
                approverToken,
                new { });
            rejectWithoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(rejectWithoutReason), ErrorCodes.ValidationFailed, 400);

            var rejectResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{low.Tasks[0].Id}/reject",
                approverToken,
                new { reason = "Missing quote" });
            rejectResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var rejected = await GetInstanceAsync(requesterToken, low.Id);
            rejected.Status.Should().Be("rejected");
            rejected.CompletedAt.Should().NotBeNull();
            rejected.Tasks[0].Status.Should().Be("rejected");
            rejected.Tasks[0].Reason.Should().Be("Missing quote");

            var parallelRejectInstance = await SubmitAsync(requesterToken, definitionName, "Parallel reject", 3500);
            (await ApproveAsync(approverToken, parallelRejectInstance.Tasks[0].Id)).StatusCode.Should().Be(HttpStatusCode.OK);
            var parallelOpen = (await GetInstanceAsync(requesterToken, parallelRejectInstance.Id)).Tasks.Where(t => t.Status == "open").ToList();
            parallelOpen.Should().HaveCount(2);
            var rejectedTask = parallelOpen[0];
            var cancelledTask = parallelOpen[1];
            var parallelReject = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{rejectedTask.Id}/reject",
                approverToken,
                new { reason = "Not compliant" });
            parallelReject.StatusCode.Should().Be(HttpStatusCode.OK);
            var parallelRejectedInstance = await GetInstanceAsync(requesterToken, parallelRejectInstance.Id);
            parallelRejectedInstance.Status.Should().Be("rejected");
            parallelRejectedInstance.Tasks.Single(t => t.Id == rejectedTask.Id).Status.Should().Be("rejected");
            parallelRejectedInstance.Tasks.Single(t => t.Id == cancelledTask.Id).Status.Should().Be("cancelled");

            var returnInstance = await SubmitAsync(requesterToken, definitionName, "Return me", 100);
            var returnWithoutReason = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{returnInstance.Tasks[0].Id}/return",
                approverToken,
                new { });
            returnWithoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var returnResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/approvals/{returnInstance.Tasks[0].Id}/return",
                approverToken,
                new { reason = "Add cost centre" });
            returnResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var returned = await GetInstanceAsync(requesterToken, returnInstance.Id);
            returned.Status.Should().Be("returned");
            returned.Tasks[0].Status.Should().Be("returned");
            returned.Tasks[0].Reason.Should().Be("Add cost centre");

            var versionedName = $"versioned-{Guid.NewGuid():N}";
            var v1 = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new
                {
                    name = versionedName,
                    steps = new object[] { new { id = "step-1", name = "First", order = 1, approverPermission = "workflow.task.act", slaHours = 12 } }
                });
            var v1Body = (await v1.Content.ReadFromJsonAsync<WorkflowDefinitionResponse>())!;
            definitionIds.Add(v1Body.Id);
            var v2 = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/workflow-definitions",
                admin.AccessToken,
                new
                {
                    name = versionedName,
                    steps = new object[] { new { id = "step-2", name = "Second", order = 1, approverPermission = "workflow.task.act", slaHours = 12 } }
                });
            v2.StatusCode.Should().Be(HttpStatusCode.OK);
            var v2Body = (await v2.Content.ReadFromJsonAsync<WorkflowDefinitionResponse>())!;
            definitionIds.Add(v2Body.Id);
            v2Body.Version.Should().Be(2);

            var allDefinitions = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/workflow-definitions", admin.AccessToken);
            var versions = (await allDefinitions.Content.ReadFromJsonAsync<List<WorkflowDefinitionResponse>>())!
                .Where(d => d.Name == versionedName)
                .OrderBy(d => d.Version)
                .ToList();
            versions.Should().HaveCount(2);
            versions[0].IsActive.Should().BeFalse();
            versions[1].IsActive.Should().BeTrue();
        }
        finally
        {
            await DeleteInstancesByRequestersAsync(requester.Id);
            await DeleteDefinitionsAsync(definitionIds);
            await TestApi.CleanupUserAsync(fixture, requester);
            await TestApi.CleanupUserAsync(fixture, approver);
            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Delegation_and_escalation_rules_are_enforced()
    {
        await fixture.EnsureSeededAsync();
        var requester = await TestApi.CreateUserAsync(fixture, ApproverPermissions);
        var approver = await TestApi.CreateUserAsync(fixture, ApproverPermissions);
        var delegatee = await TestApi.CreateUserAsync(fixture, ApproverPermissions);
        try
        {
            var requesterToken = (await TestApi.LoginAsync(fixture, requester.Email)).AccessToken;
            var approverToken = (await TestApi.LoginAsync(fixture, approver.Email)).AccessToken;
            var delegateeToken = (await TestApi.LoginAsync(fixture, delegatee.Email)).AccessToken;

            var first = await SubmitAsync(requesterToken, WorkflowSeedContributor.SampleDefinitionName, "Delegate me", 100);
            var firstTask = first.Tasks[0];
            await AssignTaskAsync(firstTask.Id, approver.Id);

            var delegateToSelf = await DelegateAsync(approverToken, firstTask.Id, approver.Email, DateTimeOffset.UtcNow.AddHours(1));
            delegateToSelf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var delegateToUnknown = await DelegateAsync(approverToken, firstTask.Id, "nobody@santechture.local", DateTimeOffset.UtcNow.AddHours(1));
            delegateToUnknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var delegateTooLong = await DelegateAsync(approverToken, firstTask.Id, delegatee.Email, DateTimeOffset.UtcNow.AddDays(31));
            delegateTooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var delegated = await DelegateAsync(approverToken, firstTask.Id, delegatee.Email, DateTimeOffset.UtcNow.AddHours(1));
            delegated.StatusCode.Should().Be(HttpStatusCode.OK);

            var delegateeInbox = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/approvals?assignee=me", delegateeToken);
            var delegateeTasks = (await delegateeInbox.Content.ReadFromJsonAsync<List<WorkflowTaskResponse>>())!;
            delegateeTasks.Should().Contain(t => t.Id == firstTask.Id);

            (await ApproveAsync(delegateeToken, firstTask.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
            var approved = await GetInstanceAsync(requesterToken, first.Id);
            approved.Status.Should().Be("approved");
            approved.Tasks[0].ActedByEmail.Should().Be(delegatee.Email);

            var second = await SubmitAsync(requesterToken, WorkflowSeedContributor.SampleDefinitionName, "Expired delegation", 200);
            var secondTask = second.Tasks[0];
            await AssignTaskAsync(secondTask.Id, approver.Id);
            (await DelegateAsync(approverToken, secondTask.Id, delegatee.Email, DateTimeOffset.UtcNow.AddHours(1))).StatusCode.Should().Be(HttpStatusCode.OK);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var delegation = await db.Set<WorkflowDelegation>().SingleAsync(d => d.TaskId == secondTask.Id);
                delegation.ValidTo = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
                return 0;
            });

            var expiredInbox = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/approvals?assignee=me", delegateeToken);
            var expiredTasks = (await expiredInbox.Content.ReadFromJsonAsync<List<WorkflowTaskResponse>>())!;
            expiredTasks.Should().NotContain(t => t.Id == secondTask.Id);
            var expiredAct = await ApproveAsync(delegateeToken, secondTask.Id);
            expiredAct.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(expiredAct), ErrorCodes.Forbidden, 403);
            (await ApproveAsync(approverToken, secondTask.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

            var third = await SubmitAsync(requesterToken, WorkflowSeedContributor.SampleDefinitionName, "Escalate me", 300);
            var thirdTask = third.Tasks[0];
            await fixture.WithDbAsync(async (db, _) =>
            {
                var task = await db.Set<WorkflowTask>().SingleAsync(t => t.Id == thirdTask.Id);
                task.DueAt = DateTimeOffset.UtcNow.AddHours(-1);
                await db.SaveChangesAsync();
                return 0;
            });

            var firstRun = await fixture.WithDbAsync(async (_, services) =>
                await services.GetRequiredService<WorkflowEscalationService>().RunAsync());
            firstRun.Should().BeGreaterThanOrEqualTo(1);

            var escalatedTask = await fixture.WithDbAsync(async (db, _) =>
            {
                var task = await db.Set<WorkflowTask>().SingleAsync(t => t.Id == thirdTask.Id);
                task.EscalatedAt.Should().NotBeNull();
                var outbox = (await db.Set<OutboxMessage>().Where(m => m.Type == "workflow.task.escalated").ToListAsync())
                    .Where(m => m.Payload.Contains(thirdTask.Id.ToString(), StringComparison.Ordinal))
                    .ToList();
                outbox.Should().ContainSingle();
                return task;
            });
            escalatedTask.EscalatedAt.Should().NotBeNull();

            await fixture.WithDbAsync(async (_, services) =>
                await services.GetRequiredService<WorkflowEscalationService>().RunAsync());
            await fixture.WithDbAsync(async (db, _) =>
            {
                var outbox = (await db.Set<OutboxMessage>().Where(m => m.Type == "workflow.task.escalated").ToListAsync())
                    .Where(m => m.Payload.Contains(thirdTask.Id.ToString(), StringComparison.Ordinal))
                    .ToList();
                outbox.Should().ContainSingle();
                return 0;
            });

            var overdueInbox = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/approvals?assignee=me", approverToken);
            var overdueTasks = (await overdueInbox.Content.ReadFromJsonAsync<List<WorkflowTaskResponse>>())!;
            overdueTasks.Should().Contain(t => t.Id == thirdTask.Id && t.IsOverdue && t.EscalatedAt != null);
        }
        finally
        {
            await DeleteInstancesByRequestersAsync(requester.Id);
            await TestApi.CleanupUserAsync(fixture, requester);
            await TestApi.CleanupUserAsync(fixture, approver);
            await TestApi.CleanupUserAsync(fixture, delegatee);
        }
    }

    private static int SequenceNumber(string documentNo) =>
        int.Parse(documentNo[(documentNo.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);

    private async Task<WorkflowInstanceResponse> SubmitAsync(string accessToken, string definitionName, string title, int amount)
    {
        var response = await TestApi.SendAsync(
            fixture,
            HttpMethod.Post,
            "/api/v1/workflow-instances",
            accessToken,
            new { definitionName, title, payload = new { amount } });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WorkflowInstanceResponse>())!;
    }

    private Task<HttpResponseMessage> ApproveAsync(string accessToken, Guid taskId) =>
        TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/approvals/{taskId}/approve", accessToken, new { reason = "Approved" });

    private Task<HttpResponseMessage> DelegateAsync(string accessToken, Guid taskId, string email, DateTimeOffset validTo) =>
        TestApi.SendAsync(
            fixture,
            HttpMethod.Post,
            $"/api/v1/approvals/{taskId}/delegate",
            accessToken,
            new { delegateToEmail = email, validTo });

    private async Task<WorkflowInstanceResponse> GetInstanceAsync(string accessToken, Guid instanceId)
    {
        var response = await TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/workflow-instances/{instanceId}", accessToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WorkflowInstanceResponse>())!;
    }

    private Task AssignTaskAsync(Guid taskId, Guid assigneeUserId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var task = await db.Set<WorkflowTask>().SingleAsync(t => t.Id == taskId);
            task.AssigneeUserId = assigneeUserId;
            await db.SaveChangesAsync();
            return 0;
        });

    private Task DeleteInstancesByRequestersAsync(Guid requesterId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var instances = await db.Set<WorkflowInstance>().Where(i => i.RequestedBy == requesterId).ToListAsync();
            db.Set<WorkflowInstance>().RemoveRange(instances);
            await db.SaveChangesAsync();
            return 0;
        });

    private Task DeleteDefinitionsAsync(IReadOnlyCollection<Guid> definitionIds) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var ids = definitionIds.ToList();
            var definitions = await db.Set<WorkflowDefinition>().Where(d => ids.Contains(d.Id)).ToListAsync();
            db.Set<WorkflowDefinition>().RemoveRange(definitions);
            await db.SaveChangesAsync();
            return 0;
        });
}
