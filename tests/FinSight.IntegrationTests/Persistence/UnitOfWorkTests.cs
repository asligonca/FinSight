using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Support.Models;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.IntegrationTests.Persistence;

public sealed record MailRequested(long UserId, string Email, string RawToken) : IHasUserId;

public sealed record Ping(string Name);

// Commit sonrası olay dağıtımı (Spring @TransactionalEventListener AFTER_COMMIT) ve @Transactional katılım kuralları
[Collection(DatabaseCollection.Name)]
public class UnitOfWorkTests(PostgresTemplateFixture fixture)
{
    // Test dinleyicisi: çağrı anında kullanıcı satırının DİĞER bağlantıdan görünüp görünmediğini de kaydeder (commit sonrası kanıtı)
    private sealed class Recorder(TestDatabase db)
    {
        public List<string> Calls { get; } = [];
        public List<bool> RowVisible { get; } = [];
        public Func<MailRequested, Task>? Behavior { get; set; }

        public async Task RecordAsync(string call)
        {
            Calls.Add(call);
            RowVisible.Add(await db.ScalarAsync<long>("SELECT count(*) FROM users") > 0);
        }
    }

    private sealed class MailHandler(Recorder recorder) : IAfterCommitHandler<MailRequested>
    {
        public async Task HandleAsync(MailRequested domainEvent, CancellationToken cancellationToken)
        {
            await recorder.RecordAsync($"mail:{domainEvent.UserId}");
            if (recorder.Behavior is { } behavior)
            {
                await behavior(domainEvent);
            }
        }
    }

    private sealed class SecondMailHandler(Recorder recorder) : IAfterCommitHandler<MailRequested>
    {
        public Task HandleAsync(MailRequested domainEvent, CancellationToken cancellationToken) => recorder.RecordAsync($"second:{domainEvent.UserId}");
    }

    private sealed class PingHandler(Recorder recorder) : IAfterCommitHandler<Ping>
    {
        public Task HandleAsync(Ping domainEvent, CancellationToken cancellationToken) => recorder.RecordAsync($"ping:{domainEvent.Name}");
    }

    private sealed class Setup : IAsyncDisposable
    {
        public required TestHarness Harness { get; init; }
        public required Recorder Recorder { get; init; }
        public required AsyncServiceScope Scope { get; init; }
        public required TestDatabase Db { get; init; }

        public IUnitOfWork Uow => Scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        public IDomainEvents Events => Scope.ServiceProvider.GetRequiredService<IDomainEvents>();
        public FinSightDbContext Context => Scope.ServiceProvider.GetRequiredService<FinSightDbContext>();

        public async ValueTask DisposeAsync()
        {
            await Scope.DisposeAsync();
            await Harness.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    private async Task<Setup> CreateAsync(bool secondHandler = false)
    {
        var db = await fixture.CreateDatabaseAsync();
        var recorder = new Recorder(db);
        var harness = TestHarness.Create(db, configure: s =>
        {
            s.AddSingleton(recorder);
            s.AddScoped<IAfterCommitHandler<MailRequested>, MailHandler>();
            if (secondHandler)
            {
                s.AddScoped<IAfterCommitHandler<MailRequested>, SecondMailHandler>();
            }
            s.AddScoped<IAfterCommitHandler<Ping>, PingHandler>();
        });
        return new Setup { Harness = harness, Recorder = recorder, Scope = harness.CreateScope(), Db = db };
    }

    private static TestUser User(string email) => new() { FirstName = "A", Email = email };

    private static async Task<long> UserCountAsync(TestDatabase db) => await db.ScalarAsync<long>("SELECT count(*) FROM users");

    // ---- commit ----

    [Fact]
    public async Task Execute_commits_andFlushesChangesWithoutExplicitSaveChanges()
    {
        await using var s = await CreateAsync();

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("a@example.com"));
            return Task.CompletedTask;
        });

        (await UserCountAsync(s.Db)).Should().Be(1);
    }

    [Fact]
    public async Task Execute_returnsWorkResult()
    {
        await using var s = await CreateAsync();

        var result = await s.Uow.ExecuteAsync(_ => Task.FromResult(42));

        result.Should().Be(42);
    }

    [Fact]
    public async Task Execute_raisedEvent_isDispatchedOnlyAfterCommit()
    {
        await using var s = await CreateAsync();

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("a@example.com"));
            s.Events.Raise(new MailRequested(7, "a@example.com", "raw"));
            s.Recorder.Calls.Should().BeEmpty("olay commit'ten ÖNCE işlenmez");
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().Equal("mail:7");
        s.Recorder.RowVisible.Should().Equal(true);   // handler çalışırken satır başka bağlantıdan görünür = commit olmuş
    }

    [Fact]
    public async Task Execute_multipleEvents_areDispatchedInRaiseOrder()
    {
        await using var s = await CreateAsync();

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new MailRequested(1, "x", "t"));
            s.Events.Raise(new Ping("p"));
            s.Events.Raise(new MailRequested(2, "y", "t"));
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().Equal("mail:1", "ping:p", "mail:2");
    }

    [Fact]
    public async Task Execute_eventWithTwoHandlers_runsBoth()
    {
        await using var s = await CreateAsync(secondHandler: true);

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new MailRequested(3, "x", "t"));
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().BeEquivalentTo("mail:3", "second:3");
    }

    [Fact]
    public async Task Execute_eventWithoutHandler_isIgnored()
    {
        await using var s = await CreateAsync();

        var act = async () => await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new Uri("http://nobody.listens/"));
            return Task.CompletedTask;
        });

        await act.Should().NotThrowAsync();
    }

    // ---- rollback ----

    [Fact]
    public async Task Execute_workThrows_rollsBackAndDropsEventsAndRethrows()
    {
        await using var s = await CreateAsync();

        var act = async () => await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("a@example.com"));
            s.Events.Raise(new MailRequested(1, "a@example.com", "raw"));
            throw new InvalidOperationException("boom");
        });

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("boom");
        (await UserCountAsync(s.Db)).Should().Be(0);
        s.Recorder.Calls.Should().BeEmpty();
        s.Uow.InTransaction.Should().BeFalse();
    }

    [Fact]
    public async Task Execute_constraintViolationAtCommit_rollsBackAndDropsEvents()
    {
        await using var s = await CreateAsync();

        var act = async () => await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("dup@example.com"));
            s.Context.Set<TestUser>().Add(User("dup@example.com"));   // uk_users_email
            s.Events.Raise(new MailRequested(1, "dup@example.com", "raw"));
            return Task.CompletedTask;
        });

        (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<Npgsql.PostgresException>()
            .Which.ConstraintName.Should().Be("uk_users_email");
        (await UserCountAsync(s.Db)).Should().Be(0);
        s.Recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_afterRollback_contextIsUsableAndStaleEntitiesAreGone()
    {
        await using var s = await CreateAsync();
        var failing = async () => await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("a@example.com"));
            throw new InvalidOperationException();
        });
        await failing.Should().ThrowAsync<InvalidOperationException>();

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("b@example.com"));
            return Task.CompletedTask;
        });

        (await UserCountAsync(s.Db)).Should().Be(1);
        (await s.Db.ScalarAsync<string>("SELECT email FROM users")).Should().Be("b@example.com");
    }

    // ---- transaction yok ----

    [Fact]
    public async Task Raise_outsideTransaction_isNotProcessed_evenAfterALaterCommit()
    {
        await using var s = await CreateAsync();

        s.Events.Raise(new MailRequested(1, "x", "t"));
        await s.Uow.ExecuteAsync(_ => Task.CompletedTask);

        s.Recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task InTransaction_isTrueOnlyInsideExecute()
    {
        await using var s = await CreateAsync();
        var inside = false;

        s.Uow.InTransaction.Should().BeFalse();
        await s.Uow.ExecuteAsync(_ =>
        {
            inside = s.Uow.InTransaction;
            return Task.CompletedTask;
        });

        inside.Should().BeTrue();
        s.Uow.InTransaction.Should().BeFalse();
    }

    // ---- iç içe katılım ----

    [Fact]
    public async Task Execute_nested_joinsOuterTransactionAndDispatchesAfterOutermostCommit()
    {
        await using var s = await CreateAsync();

        await s.Uow.ExecuteAsync(async ct =>
        {
            await s.Uow.ExecuteAsync(_ =>
            {
                s.Context.Set<TestUser>().Add(User("inner@example.com"));
                s.Events.Raise(new Ping("inner"));
                return Task.CompletedTask;
            }, ct);

            s.Recorder.Calls.Should().BeEmpty("iç işlem bitti ama dış transaction henüz commit olmadı");
            (await UserCountAsync(s.Db)).Should().Be(0);
            s.Events.Raise(new Ping("outer"));
        });

        s.Recorder.Calls.Should().Equal("ping:inner", "ping:outer");
        (await UserCountAsync(s.Db)).Should().Be(1);
    }

    [Fact]
    public async Task Execute_nestedResult_isReturnedFromInnerCall()
    {
        await using var s = await CreateAsync();

        var result = await s.Uow.ExecuteAsync(async ct => await s.Uow.ExecuteAsync(_ => Task.FromResult("inner"), ct));

        result.Should().Be("inner");
    }

    [Fact]
    public async Task Execute_outerFailsAfterNestedSucceeded_rollsEverythingBack()
    {
        await using var s = await CreateAsync();

        var act = async () => await s.Uow.ExecuteAsync(async ct =>
        {
            await s.Uow.ExecuteAsync(_ =>
            {
                s.Context.Set<TestUser>().Add(User("inner@example.com"));
                s.Events.Raise(new Ping("inner"));
                return Task.CompletedTask;
            }, ct);
            throw new InvalidOperationException("outer failed");
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await UserCountAsync(s.Db)).Should().Be(0);
        s.Recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_nestedFailureSwallowedByOuter_commitFailsAsRollbackOnly()
    {
        // Spring UnexpectedRollbackException: iç katılımcı hata aldı, dış katman yutup devam etti -> commit YAPILAMAZ
        await using var s = await CreateAsync();

        var act = async () => await s.Uow.ExecuteAsync(async ct =>
        {
            s.Context.Set<TestUser>().Add(User("outer@example.com"));
            s.Events.Raise(new Ping("outer"));
            try
            {
                await s.Uow.ExecuteAsync(_ => throw new InvalidOperationException("inner failed"), ct);
            }
            catch (InvalidOperationException)
            {
                // dış katman hatayı yuttu
            }
        });

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("rollback-only");
        (await UserCountAsync(s.Db)).Should().Be(0);
        s.Recorder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_afterRollbackOnlyFailure_nextTransactionStartsClean()
    {
        await using var s = await CreateAsync();
        var failing = async () => await s.Uow.ExecuteAsync(async ct =>
        {
            try
            {
                await s.Uow.ExecuteAsync(_ => throw new InvalidOperationException("inner"), ct);
            }
            catch (InvalidOperationException)
            {
            }
        });
        await failing.Should().ThrowAsync<InvalidOperationException>();

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("ok@example.com"));
            return Task.CompletedTask;
        });

        (await UserCountAsync(s.Db)).Should().Be(1);
    }

    // ---- handler hataları ----

    [Fact]
    public async Task Handler_throws_isCaughtAndLoggedWithUserIdOnly_dataStaysCommitted()
    {
        await using var s = await CreateAsync();
        s.Recorder.Behavior = _ => throw new InvalidOperationException("SMTP down for secret-token-123 / victim@example.com");

        var act = async () => await s.Uow.ExecuteAsync(_ =>
        {
            s.Context.Set<TestUser>().Add(User("victim@example.com"));
            s.Events.Raise(new MailRequested(99, "victim@example.com", "secret-token-123"));
            return Task.CompletedTask;
        });

        await act.Should().NotThrowAsync();
        (await UserCountAsync(s.Db)).Should().Be(1);
        var error = s.Harness.Logs.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Which;
        error.Message.Should().Contain("userId=99").And.Contain("MailRequested").And.NotContain("secret-token-123").And.NotContain("victim@example.com");
        error.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task Handler_throws_otherHandlersAndEventsStillRun()
    {
        await using var s = await CreateAsync(secondHandler: true);
        s.Recorder.Behavior = _ => throw new InvalidOperationException("first handler fails");

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new MailRequested(1, "x", "t"));
            s.Events.Raise(new Ping("after"));
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().Equal("mail:1", "second:1", "ping:after");
    }

    [Fact]
    public async Task Handler_throwsOnEventWithoutUserId_isLoggedWithoutUserId()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, configure: s => s.AddScoped<IAfterCommitHandler<Ping>, ThrowingPingHandler>());
        await using var scope = harness.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteAsync(_ =>
        {
            scope.ServiceProvider.GetRequiredService<IDomainEvents>().Raise(new Ping("p"));
            return Task.CompletedTask;
        });

        harness.Logs.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Which.Message.Should().NotContain("userId");
    }

    private sealed class ThrowingPingHandler : IAfterCommitHandler<Ping>
    {
        public Task HandleAsync(Ping domainEvent, CancellationToken cancellationToken) => throw new InvalidOperationException("nope");
    }

    [Fact]
    public async Task Handler_raisesFurtherEvent_isDroppedBecauseNoTransactionIsActive()
    {
        await using var s = await CreateAsync();
        s.Recorder.Behavior = _ =>
        {
            s.Events.Raise(new Ping("from-handler"));
            return Task.CompletedTask;
        };

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new MailRequested(1, "x", "t"));
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().Equal("mail:1");
    }

    [Fact]
    public async Task Handler_startingItsOwnUnitOfWork_dispatchesItsEventsAfterItsOwnCommit()
    {
        await using var s = await CreateAsync();
        s.Recorder.Behavior = async _ => await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new Ping("nested-tx"));
            return Task.CompletedTask;
        });

        await s.Uow.ExecuteAsync(_ =>
        {
            s.Events.Raise(new MailRequested(1, "x", "t"));
            return Task.CompletedTask;
        });

        s.Recorder.Calls.Should().Equal("mail:1", "ping:nested-tx");
    }

    [Fact]
    public async Task Execute_cancellationBeforeCommit_rollsBack()
    {
        await using var s = await CreateAsync();
        using var cts = new CancellationTokenSource();

        var act = async () => await s.Uow.ExecuteAsync(async ct =>
        {
            s.Context.Set<TestUser>().Add(User("a@example.com"));
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        }, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        (await UserCountAsync(s.Db)).Should().Be(0);
    }
}
