using FinSight.Modules.Finance.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinSight.Modules.Finance.Entities;

internal sealed class CardConfiguration : IEntityTypeConfiguration<Card>
{
    public void Configure(EntityTypeBuilder<Card> builder)
    {
        builder.ToTable("cards", t =>
        {
            t.HasCheckConstraint("chk_cards_type", "type IN ('DEBIT', 'CREDIT')");
            t.HasCheckConstraint("chk_cards_name_trimmed", "btrim(name) <> '' AND name = btrim(name)");
            t.HasCheckConstraint("chk_cards_bank_name_trimmed", "btrim(bank_name) <> '' AND bank_name = btrim(bank_name)");
            t.HasCheckConstraint("chk_cards_last_four", "last_four ~ '^[0-9]{4}$'");
            t.HasCheckConstraint("chk_cards_color", "color ~ '^#[0-9A-F]{6}$'");
            t.HasCheckConstraint("chk_cards_balance_finite", "balance <> 'NaN'::numeric");
            t.HasCheckConstraint("chk_cards_credit_limit_finite", "credit_limit <> 'NaN'::numeric");
            t.HasCheckConstraint("chk_cards_available_limit_finite", "available_limit <> 'NaN'::numeric");
            t.HasCheckConstraint(
                "chk_cards_type_amounts",
                "(type = 'DEBIT' AND balance IS NOT NULL AND credit_limit IS NULL AND available_limit IS NULL) OR (type = 'CREDIT' AND balance IS NULL AND credit_limit IS NOT NULL AND available_limit IS NOT NULL)");
            t.HasCheckConstraint("chk_cards_balance_non_negative", "balance >= 0");
            t.HasCheckConstraint("chk_cards_credit_limit_positive", "credit_limit > 0");
            t.HasCheckConstraint("chk_cards_available_limit_range", "available_limit >= 0 AND available_limit <= credit_limit");
        });

        builder.HasKey(c => c.Id).HasName("pk_cards");
        builder.Property(c => c.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(c => c.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(c => c.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(FinanceLimits.NameMax).IsRequired();
        builder.Property(c => c.BankName).HasColumnName("bank_name").HasMaxLength(FinanceLimits.NameMax).IsRequired();
        builder.Property(c => c.LastFour).HasColumnName("last_four").HasMaxLength(Card.LastFourLength);
        builder.Property(c => c.Color).HasColumnName("color").HasMaxLength(7).IsRequired();
        builder.Property(c => c.Balance).HasColumnName("balance").HasPrecision(14, 2);
        builder.Property(c => c.CreditLimit).HasColumnName("credit_limit").HasPrecision(14, 2);
        builder.Property(c => c.AvailableLimit).HasColumnName("available_limit").HasPrecision(14, 2);
        builder.Property(c => c.AmountsUpdatedAt).HasColumnName("amounts_updated_at").IsRequired();
        builder.Property(c => c.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(c => c.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Ignore(c => c.UsedAmount);
        builder.Ignore(c => c.UsagePercent);

        builder.HasIndex(c => new { c.Id, c.UserId }).IsUnique().HasDatabaseName("uk_cards_id_user");
    }
}
