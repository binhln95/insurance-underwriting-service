using FluentAssertions;
using UnderwritingService.Domain.Cases;
using UnderwritingService.Domain.Common;
using UnderwritingService.Domain.Rules;
using static UnderwritingService.UnitTests.Domain.TestData;

namespace UnderwritingService.UnitTests.Domain;

public class UnderwritingCaseTests
{
    private static AssessmentResult Assess(UnderwritingCase c) =>
        UnderwritingRuleEngine.Evaluate(DefaultRuleSet.Definition, c.CurrentSnapshot.Data, DateOnly.FromDateTime(Now));

    private static string[] EventTypes(UnderwritingCase c) =>
        c.DomainEvents.Select(e => e.GetType().Name.Replace("DomainEvent", string.Empty)).ToArray();

    [Fact]
    public void Submit_opens_a_submitted_case_with_snapshot_version_1()
    {
        var c = NewCase();

        c.Status.Should().Be(UnderwritingCaseStatus.Submitted);
        c.Snapshots.Should().ContainSingle().Which.Version.Should().Be(1);
        c.History.Should().ContainSingle(h => h.FromStatus == UnderwritingCaseStatus.Draft && h.ToStatus == UnderwritingCaseStatus.Submitted);
        EventTypes(c).Should().Equal("UnderwritingRequested");
    }

    [Fact]
    public void Automatic_approval_completes_the_case()
    {
        var c = NewCase();
        c.ClearDomainEvents();

        var assessment = c.RecordAssessment(Assess(c), Now);

        c.Status.Should().Be(UnderwritingCaseStatus.Completed);
        c.CompletedAt.Should().Be(Now);
        c.CurrentAssessmentId.Should().Be(assessment.Id);
        c.CurrentDecision!.DecisionType.Should().Be(DecisionType.Approved);
        c.CurrentDecision.DecisionSource.Should().Be(DecisionSource.Automated);
        c.CurrentDecision.AssessmentId.Should().Be(assessment.Id);
        assessment.SnapshotVersion.Should().Be(1);
        assessment.RuleResults.Should().HaveCount(DefaultRuleSet.Definition.Rules.Count);
        EventTypes(c).Should().Equal("UnderwritingStarted", "UnderwritingAssessmentCompleted", "UnderwritingApproved");
        c.History.Select(h => h.ToStatus).Should().Equal(
            UnderwritingCaseStatus.Submitted, UnderwritingCaseStatus.Assessing, UnderwritingCaseStatus.Completed);
    }

    [Fact]
    public void Referral_then_manual_approval_with_conditions_keeps_both_decisions()
    {
        var c = NewCase(Snapshot(insureds: Insured(medical: new MedicalDeclaration(true, ["HEART_DISEASE"]))));
        c.RecordAssessment(Assess(c), Now);

        c.Status.Should().Be(UnderwritingCaseStatus.Referred);
        c.OpenReferral!.ReviewStatus.Should().Be(ReferralReviewStatus.PendingAssignment);

        c.AssignUnderwriter("uw-1", "lead-1", Now);
        c.OpenReferral!.ReviewStatus.Should().Be(ReferralReviewStatus.Assigned);
        c.ClearDomainEvents();

        var decision = c.RecordManualDecision(
            DecisionType.ApprovedWithConditions, ["CARDIAC_HISTORY"],
            [new ConditionSpec(ConditionType.Exclusion, "EXCLUDE_HEART_DISEASE", "Heart disease excluded", new Dictionary<string, string>())],
            null, "Reviewed cardiology report", "uw-1", mayOverrideAssignment: false, Now);

        c.Status.Should().Be(UnderwritingCaseStatus.Completed);
        c.Decisions.Should().HaveCount(2);
        c.Decisions[0].DecisionType.Should().Be(DecisionType.Referred);
        decision.DecisionSource.Should().Be(DecisionSource.Manual);
        decision.DecidedBy.Should().Be("uw-1");
        c.Referrals.Single().ReviewStatus.Should().Be(ReferralReviewStatus.Completed);
        var approved = c.DomainEvents.OfType<UnderwritingApprovedDomainEvent>().Single();
        approved.DecisionType.Should().Be(DecisionType.ApprovedWithConditions);
        approved.ConditionCodes.Should().Equal("EXCLUDE_HEART_DISEASE");
    }

    [Fact]
    public void Only_the_assigned_underwriter_or_a_supervisor_decides()
    {
        var c = NewCase(EventSnapshot());
        c.RecordAssessment(Assess(c), Now);
        c.AssignUnderwriter("uw-1", null, Now);

        var act = () => c.RecordManualDecision(DecisionType.Declined, ["X"], null, null, null, "uw-2", false, Now);
        act.Should().Throw<DomainException>().Which.Code.Should().Be("underwriting.not_assigned_underwriter");

        c.RecordManualDecision(DecisionType.Declined, ["OUTSIDE_APPETITE"], null, null, null, "lead", mayOverrideAssignment: true, Now);
        c.Status.Should().Be(UnderwritingCaseStatus.Completed);
    }

    [Theory]
    [InlineData(DecisionType.Declined)]
    [InlineData(DecisionType.ApprovedWithConditions)]
    [InlineData(DecisionType.MoreInformationRequired)]
    [InlineData(DecisionType.Referred)]
    public void Manual_decisions_need_their_details(DecisionType type)
    {
        var c = NewCase(EventSnapshot());
        c.RecordAssessment(Assess(c), Now);

        var act = () => c.RecordManualDecision(type, null, null, null, null, "uw-1", false, Now);
        act.Should().Throw<DomainException>().Which.Code.Should().Be("decision.invalid");
    }

    [Fact]
    public void More_information_then_resubmission_reassesses_on_a_new_snapshot()
    {
        var c = NewCase(Snapshot(insureds: Insured(medical: new MedicalDeclaration(false, []))));
        c.RecordAssessment(Assess(c), Now);
        c.Status.Should().Be(UnderwritingCaseStatus.PendingInformation);
        c.CurrentDecision!.RequestedItems.Should().Equal("MEDICAL_DECLARATION:self");

        c.Resubmit(Snapshot(), SubmissionChannel.Api, "user-1", Now.AddDays(1));
        c.Status.Should().Be(UnderwritingCaseStatus.Submitted);
        var second = c.RecordAssessment(Assess(c), Now.AddDays(1));

        second.AssessmentNumber.Should().Be(2);
        second.SnapshotVersion.Should().Be(2);
        c.Status.Should().Be(UnderwritingCaseStatus.Completed);
        c.Assessments.Should().HaveCount(2);
        c.Snapshots.Should().HaveCount(2);
    }

    [Fact]
    public void Reassessing_a_referred_case_withdraws_its_referral()
    {
        var c = NewCase(EventSnapshot());
        c.RecordAssessment(Assess(c), Now);

        c.PrepareReassessment(Snapshot(), "uw-1", Now);
        c.RecordAssessment(Assess(c), Now);

        c.Status.Should().Be(UnderwritingCaseStatus.Completed);
        c.Referrals.Single().ReviewStatus.Should().Be(ReferralReviewStatus.Withdrawn);
    }

    [Fact]
    public void Completed_cases_are_final()
    {
        var c = NewCase();
        c.RecordAssessment(Assess(c), Now);

        FluentActions.Invoking(() => c.Cancel(null, null, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => c.PrepareReassessment(null, null, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => c.RecordAssessment(Assess(c), Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void Open_cases_can_be_cancelled()
    {
        var c = NewCase(EventSnapshot());
        c.RecordAssessment(Assess(c), Now);
        c.ClearDomainEvents();

        c.Cancel("APPLICATION_WITHDRAWN", null, Now);

        c.Status.Should().Be(UnderwritingCaseStatus.Cancelled);
        c.Referrals.Single().ReviewStatus.Should().Be(ReferralReviewStatus.Withdrawn);
        c.DomainEvents.OfType<UnderwritingCancelledDomainEvent>().Single().PreviousStatus.Should().Be(UnderwritingCaseStatus.Referred);
    }

    [Fact]
    public void Events_carry_ids_and_codes_only()
    {
        var c = NewCase(Snapshot(insureds: Insured(medical: new MedicalDeclaration(true, ["CANCER"]))));
        c.RecordAssessment(Assess(c), Now);

        var referred = c.DomainEvents.OfType<UnderwritingReferredDomainEvent>().Single();
        referred.ApplicationId.Should().Be(c.ApplicationId);
        referred.DecisionReason.Should().Be("MEDICAL_CONDITION_REVIEW");
        referred.GetType().GetProperties().Select(p => p.PropertyType)
            .Should().NotContain([typeof(ApplicationSnapshot), typeof(InsuredRiskProfile), typeof(MedicalDeclaration)]);
    }
}
