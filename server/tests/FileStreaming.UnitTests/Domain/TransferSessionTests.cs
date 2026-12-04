namespace FileStreaming.UnitTests.Domain;

public class TransferSessionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static TransferSession Start(long length = 1000) =>
        TransferSession.Start(Guid.NewGuid(), "a.bin", "client", "dl-1", length, T0);

    [Fact]
    public void New_session_is_active_with_the_file_length_expected()
    {
        var session = Start();

        Assert.True(session.IsActive);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.Equal(1000, session.BytesExpected);
        Assert.Equal(0, session.BytesSent);
        Assert.Null(session.End);
    }

    [Fact]
    public void Bytes_are_added_and_non_positive_counts_are_ignored()
    {
        var session = Start();

        session.AddBytes(100);
        session.AddBytes(0);
        session.AddBytes(-5);

        Assert.Equal(100, session.BytesSent);
    }

    [Fact]
    public void Fully_sent_range_is_completed_and_keeps_its_range()
    {
        var session = Start();
        session.AddBytes(100);

        var end = session.Finish(new TransferOutcome(206, 100, new ByteRange(0, 99), false), T0.AddSeconds(1));

        Assert.Equal(SessionStatus.Completed, end.Status);
        Assert.Equal(new ByteRange(0, 99), end.Range);
        Assert.Equal(100, session.BytesExpected);
        Assert.Null(end.ErrorCode);
        Assert.False(session.IsActive);
    }

    [Fact]
    public void Partly_sent_transfer_is_interrupted_not_failed()
    {
        var session = Start();
        session.AddBytes(400);

        var end = session.Finish(new TransferOutcome(200, 1000, null, false), T0.AddSeconds(1));

        Assert.Equal(SessionStatus.Interrupted, end.Status);
        Assert.Null(end.ErrorCode);
    }

    [Fact]
    public void Client_abort_is_interrupted_even_when_every_byte_was_read()
    {
        var session = Start(10);
        session.AddBytes(10);

        var end = session.Finish(new TransferOutcome(200, 10, null, ClientAborted: true), T0);

        Assert.Equal(SessionStatus.Interrupted, end.Status);
    }

    [Fact]
    public void Status_416_fails_with_range_not_satisfiable_and_nothing_expected()
    {
        var session = Start();

        var end = session.Finish(new TransferOutcome(416, 0, null, false), T0);

        Assert.Equal(SessionStatus.Failed, end.Status);
        Assert.Equal(ErrorCodes.RangeNotSatisfiable, end.ErrorCode);
        Assert.Equal(0, end.BytesExpected);
    }

    [Fact]
    public void Not_modified_completes_with_nothing_expected_instead_of_looking_interrupted()
    {
        var session = Start(1000);

        var end = session.Finish(new TransferOutcome(304, null, null, false), T0);

        Assert.Equal(SessionStatus.Completed, end.Status);
        Assert.Equal(0, end.BytesExpected);
        Assert.Null(end.ErrorCode);
    }

    [Fact]
    public void Server_error_fails_with_server_error()
    {
        var session = Start();

        var end = session.Finish(new TransferOutcome(500, null, null, false), T0);

        Assert.Equal(SessionStatus.Failed, end.Status);
        Assert.Equal(ErrorCodes.ServerError, end.ErrorCode);
    }

    [Fact]
    public void Response_without_length_keeps_the_file_length_as_expected()
    {
        var session = Start(50);
        session.AddBytes(50);

        var end = session.Finish(new TransferOutcome(200, null, null, false), T0);

        Assert.Equal(50, end.BytesExpected);
        Assert.Equal(SessionStatus.Completed, end.Status);
    }

    [Fact]
    public void A_session_cannot_end_twice()
    {
        var session = Start();
        session.Finish(new TransferOutcome(200, 0, null, true), T0);

        var error = Assert.Throws<InvalidSessionTransitionException>(
            () => session.Finish(new TransferOutcome(200, 0, null, false), T0));

        Assert.Equal(session.Id, error.SessionId);
        Assert.Equal(SessionStatus.Interrupted, session.Status);
    }

    [Fact]
    public void Rejected_request_is_failed_from_the_start()
    {
        var session = TransferSession.Rejected(Guid.NewGuid(), "missing.bin", null, null, 404, ErrorCodes.FileNotFound, T0);

        Assert.Equal(SessionStatus.Failed, session.Status);
        Assert.Equal(404, session.End!.StatusCode);
        Assert.Equal(ErrorCodes.FileNotFound, session.End.ErrorCode);
        Assert.Equal(TimeSpan.Zero, session.Duration(T0.AddHours(1)));
    }

    [Fact]
    public void Long_file_names_are_shortened_for_the_record()
    {
        var session = TransferSession.Start(Guid.NewGuid(), new string('x', 300), null, null, 1, T0);

        Assert.Equal(FileNameRules.MaxStoredLength, session.FileName.Length);
    }

    [Fact]
    public void Speed_sample_uses_bytes_since_the_previous_sample()
    {
        var session = Start(10_000);
        session.AddBytes(1000);
        Assert.Equal(1000, session.SampleSpeed(1.0));

        session.AddBytes(500);
        Assert.Equal(1000, session.SampleSpeed(0.5));
        Assert.Equal(1000, session.CurrentBytesPerSecond);
    }

    [Fact]
    public void Speed_is_zero_for_a_zero_interval_and_after_the_end()
    {
        var session = Start();
        session.AddBytes(100);

        Assert.Equal(0, session.SampleSpeed(0));

        session.Finish(new TransferOutcome(200, 100, null, false), T0);
        session.AddBytes(1);
        Assert.Equal(0, session.SampleSpeed(1));
        Assert.Equal(0, session.CurrentBytesPerSecond);
    }

    [Fact]
    public void Duration_and_average_speed_grow_while_active_and_stop_at_the_end()
    {
        var session = Start();
        session.AddBytes(500);

        Assert.Equal(TimeSpan.FromSeconds(2), session.Duration(T0.AddSeconds(2)));
        Assert.Equal(250, session.AverageBytesPerSecond(T0.AddSeconds(2)));

        session.Finish(new TransferOutcome(200, 1000, null, false), T0.AddSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(5), session.Duration(T0.AddHours(1)));
        Assert.Equal(100, session.AverageBytesPerSecond(T0.AddHours(1)));
        Assert.Equal(0, Start().AverageBytesPerSecond(T0)); // zero duration: no division by zero
    }

    [Fact]
    public void Restored_session_keeps_its_state()
    {
        var end = new TransferEnd(SessionStatus.Completed, 206, null, new ByteRange(10, 19), 10, T0.AddSeconds(1));

        var session = TransferSession.Restore(Guid.Empty, "a.bin", "c", "t", T0, 10, 10, end);

        Assert.Equal(SessionStatus.Completed, session.Status);
        Assert.Equal(10, session.BytesSent);
        Assert.Equal(10, session.BytesExpected);
        Assert.Equal(new ByteRange(10, 19), session.End!.Range);
        Assert.Equal(10, session.End.Range!.Value.Length);
    }

    [Fact]
    public void Restored_active_session_can_still_end()
    {
        var session = TransferSession.Restore(Guid.Empty, "a.bin", null, null, T0, 100, 40, null);

        var end = session.Finish(new TransferOutcome(200, 100, null, false), T0.AddSeconds(1));

        Assert.Equal(SessionStatus.Interrupted, end.Status);
    }
}
