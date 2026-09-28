using System.Data;
using System.Security.Cryptography;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>A client's profile: holders, personal, NRI, nominee, bank and document data, with ADO.NET.</summary>
public sealed class ClientRepository(IDb db) : IClientRepository
{
    public async Task<int?> GetClientIdForUserAsync(int userId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT ClientId FROM dbo.Clients WHERE UserId = @UserId;");
        command.AddParam("@UserId", SqlDbType.Int, userId);
        return await command.ExecuteScalarAsync(ct) is int id ? id : null;
    }

    /// <summary>
    /// Loads the whole profile in one round trip: one command with nine SELECTs, read one result set at a time with
    /// NextResultAsync. The documents' file bytes are not loaded here.
    /// </summary>
    public async Task<ClientProfile?> GetProfileAsync(int clientId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT c.ClientId, c.UserId, c.DemoUcc, c.ClientType, c.HoldingMode, c.RiskProfile, c.RiskScore, c.RiskProfiledAt, c.CreatedAt,
                   u.FullName, u.Email, u.Mobile, u.IsActive
            FROM dbo.Clients c JOIN dbo.Users u ON u.UserId = c.UserId WHERE c.ClientId = @ClientId;

            SELECT o.*, v.FullName AS VerifiedBy, r.FullName AS ReadyBy
            FROM dbo.ClientOnboarding o
            LEFT JOIN dbo.Users v ON v.UserId = o.VerifiedByUserId
            LEFT JOIN dbo.Users r ON r.UserId = o.InvestmentReadyByUserId
            WHERE o.ClientId = @ClientId;

            SELECT * FROM dbo.ClientHolders WHERE ClientId = @ClientId;
            SELECT * FROM dbo.ClientPersonalDetails WHERE ClientId = @ClientId;
            SELECT * FROM dbo.ClientNriDetails WHERE ClientId = @ClientId;
            SELECT * FROM dbo.ClientNominees WHERE ClientId = @ClientId ORDER BY NomineeId;
            SELECT * FROM dbo.ClientBankDetails WHERE ClientId = @ClientId;

            SELECT DocumentId, ClientId, DocumentType, OriginalFileName, ContentType, SizeBytes, IsCurrent,
                   ReviewStatus, ReviewRemarks, ReviewedAt, UploadedByRole, UploadedAt
            FROM dbo.ClientDocuments WHERE ClientId = @ClientId AND IsCurrent = 1;

            SELECT s.*, u.FullName AS ReviewedBy
            FROM dbo.OnboardingSectionStatus s LEFT JOIN dbo.Users u ON u.UserId = s.ReviewedByUserId
            WHERE s.ClientId = @ClientId;
            """);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);

        if (!await r.ReadAsync(ct)) return null;
        var profile = new ClientProfile
        {
            Client = new Client
            {
                ClientId = r.Int("ClientId"), UserId = r.Int("UserId"), DemoUcc = r.Str("DemoUcc"),
                ClientType = r.StrOrNull("ClientType"), HoldingMode = r.StrOrNull("HoldingMode"),
                RiskProfile = r.StrOrNull("RiskProfile"), RiskScore = r.IntOrNull("RiskScore"), RiskProfiledAt = r.DateOrNull("RiskProfiledAt"),
                CreatedAt = r.Date("CreatedAt"), FullName = r.Str("FullName"), Email = r.Str("Email"), Mobile = r.StrOrNull("Mobile"),
                IsActive = r.Bool("IsActive"),
            },
        };

        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            profile.Onboarding = new ClientOnboarding
            {
                ClientId = clientId, Status = r.Str("Status"), CurrentStep = r.Int("CurrentStep"), NomineeDecision = r.StrOrNull("NomineeDecision"),
                StartedAt = r.DateOrNull("StartedAt"), SubmittedAt = r.DateOrNull("SubmittedAt"),
                VerifiedAt = r.DateOrNull("VerifiedAt"), VerifiedBy = r.StrOrNull("VerifiedBy"),
                InvestmentReadyAt = r.DateOrNull("InvestmentReadyAt"), InvestmentReadyBy = r.StrOrNull("ReadyBy"),
                InvestmentReadyNotes = r.StrOrNull("InvestmentReadyNotes"),
                RejectedAt = r.DateOrNull("RejectedAt"), RejectionReason = r.StrOrNull("RejectionReason"), UpdatedAt = r.Date("UpdatedAt"),
            };
        }

        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
        {
            profile.Holders.Add(new ClientHolder
            {
                HolderId = r.Int("HolderId"), ClientId = clientId, HolderRole = r.Str("HolderRole"), FullName = r.Str("FullName"),
                DateOfBirth = r.Date("DateOfBirth"), Gender = r.StrOrNull("Gender"), PanDemo = r.StrOrNull("PanDemo"),
                RelationshipToPrimary = r.StrOrNull("RelationshipToPrimary"), Mobile = r.StrOrNull("Mobile"), Email = r.StrOrNull("Email"),
                EnteredByRole = r.Str("EnteredByRole"), UpdatedAt = r.Date("UpdatedAt"),
            });
        }

        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            profile.Personal = new ClientPersonalDetails
            {
                ClientId = clientId, FatherOrSpouseName = r.Str("FatherOrSpouseName"), Occupation = r.Str("Occupation"),
                AnnualIncomeBand = r.Str("AnnualIncomeBand"), AddressLine1 = r.StrOrNull("AddressLine1"), AddressLine2 = r.StrOrNull("AddressLine2"),
                City = r.StrOrNull("City"), State = r.StrOrNull("State"), Pincode = r.StrOrNull("Pincode"), TaxResidency = r.Str("TaxResidency"),
                EnteredByRole = r.Str("EnteredByRole"), UpdatedAt = r.Date("UpdatedAt"),
            };
        }

        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            profile.Nri = new ClientNriDetails
            {
                ClientId = clientId, NriAccountType = r.Str("NriAccountType"), CountryOfResidence = r.Str("CountryOfResidence"),
                OverseasAddress = r.Str("OverseasAddress"), OverseasCity = r.Str("OverseasCity"), PassportNumberDemo = r.Str("PassportNumberDemo"),
                EnteredByRole = r.Str("EnteredByRole"), UpdatedAt = r.Date("UpdatedAt"),
            };
        }

        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
        {
            profile.Nominees.Add(new Nominee
            {
                NomineeId = r.Int("NomineeId"), ClientId = clientId, FullName = r.Str("FullName"), Relationship = r.Str("Relationship"),
                DateOfBirth = r.Date("DateOfBirth"), SharePercent = r.Dec("SharePercent"), GuardianName = r.StrOrNull("GuardianName"),
                EnteredByRole = r.Str("EnteredByRole"), UpdatedAt = r.Date("UpdatedAt"),
            });
        }

        await r.NextResultAsync(ct);
        if (await r.ReadAsync(ct))
        {
            profile.Bank = new BankDetails
            {
                BankDetailsId = r.Int("BankDetailsId"), ClientId = clientId, AccountHolderName = r.Str("AccountHolderName"),
                BankName = r.Str("BankName"), AccountNumberLast4 = r.Str("AccountNumberLast4"), Ifsc = r.Str("IFSC"),
                AccountType = r.Str("AccountType"), EnteredByRole = r.Str("EnteredByRole"), UpdatedAt = r.Date("UpdatedAt"),
            };
        }

        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
        {
            profile.Documents.Add(new ClientDocument
            {
                DocumentId = r.Int("DocumentId"), ClientId = clientId, DocumentType = r.Str("DocumentType"),
                OriginalFileName = r.Str("OriginalFileName"), ContentType = r.Str("ContentType"), SizeBytes = r.Int("SizeBytes"),
                IsCurrent = r.Bool("IsCurrent"), ReviewStatus = r.Str("ReviewStatus"), ReviewRemarks = r.StrOrNull("ReviewRemarks"),
                ReviewedAt = r.DateOrNull("ReviewedAt"), UploadedByRole = r.Str("UploadedByRole"), UploadedAt = r.Date("UploadedAt"),
            });
        }

        await r.NextResultAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var section = new SectionReview
            {
                SectionCode = r.Str("SectionCode"), ReviewStatus = r.Str("ReviewStatus"), ReviewRemarks = r.StrOrNull("ReviewRemarks"),
                ReviewedBy = r.StrOrNull("ReviewedBy"), ReviewedAt = r.DateOrNull("ReviewedAt"),
                LastEditedByRole = r.StrOrNull("LastEditedByRole"), LastEditedAt = r.DateOrNull("LastEditedAt"),
                AwaitingClientConfirmation = r.Bool("AwaitingClientConfirmation"),
            };
            profile.Sections[section.SectionCode] = section;
        }
        return profile;
    }

    public Task SaveRegistrationAsync(int clientId, string fullName, string mobile, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Registration, edit, async (connection, tx) =>
        {
            await using var command = connection.Command("""
                UPDATE u SET FullName = @FullName, Mobile = @Mobile
                FROM dbo.Users u JOIN dbo.Clients c ON c.UserId = u.UserId
                WHERE c.ClientId = @ClientId;
                """, tx);
            command.AddParam("@FullName", SqlDbType.NVarChar, fullName, 150);
            command.AddParam("@Mobile", SqlDbType.VarChar, mobile, 10);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task SaveKycAsync(int clientId, KycUpdate kyc, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Kyc, edit, async (connection, tx) =>
        {
            await using (var command = connection.Command(
                "UPDATE dbo.Clients SET ClientType = @Type, HoldingMode = @Mode WHERE ClientId = @ClientId;", tx))
            {
                command.AddParam("@Type", SqlDbType.VarChar, kyc.ClientType, 12);
                command.AddParam("@Mode", SqlDbType.VarChar, kyc.HoldingMode, 20);
                command.AddParam("@ClientId", SqlDbType.Int, clientId);
                await command.ExecuteNonQueryAsync(ct);
            }
            await UpsertHolderAsync(connection, tx, clientId, kyc.Primary, edit, ct);

            // Sections follow the client type. Data that no longer applies (for example joint holders after switching
            // to Individual) is removed, so the review never shows stale information.
            foreach (var (section, applies) in kyc.SectionApplies)
            {
                await using var command = connection.Command("""
                    UPDATE dbo.OnboardingSectionStatus
                    SET ReviewStatus = CASE WHEN @Applies = 0 THEN 'NotApplicable'
                                            WHEN ReviewStatus = 'NotApplicable' THEN 'PendingReview'
                                            ELSE ReviewStatus END
                    WHERE ClientId = @ClientId AND SectionCode = @Section;
                    """, tx);
                command.AddParam("@Applies", SqlDbType.Bit, applies);
                command.AddParam("@ClientId", SqlDbType.Int, clientId);
                command.AddParam("@Section", SqlDbType.VarChar, section, 20);
                await command.ExecuteNonQueryAsync(ct);
            }
            await using (var cleanup = connection.Command("""
                IF @Joint = 0    DELETE dbo.ClientHolders WHERE ClientId = @ClientId AND HolderRole IN ('Second', 'Third');
                IF @Guardian = 0 DELETE dbo.ClientHolders WHERE ClientId = @ClientId AND HolderRole = 'Guardian';
                IF @Nri = 0      DELETE dbo.ClientNriDetails WHERE ClientId = @ClientId;
                IF @Nominees = 0
                BEGIN
                    DELETE dbo.ClientNominees WHERE ClientId = @ClientId;
                    UPDATE dbo.ClientOnboarding SET NomineeDecision = NULL WHERE ClientId = @ClientId;
                END
                """, tx))
            {
                cleanup.AddParam("@ClientId", SqlDbType.Int, clientId);
                cleanup.AddParam("@Joint", SqlDbType.Bit, kyc.SectionApplies.GetValueOrDefault(Sections.JointHolders));
                cleanup.AddParam("@Guardian", SqlDbType.Bit, kyc.SectionApplies.GetValueOrDefault(Sections.Guardian));
                cleanup.AddParam("@Nri", SqlDbType.Bit, kyc.SectionApplies.GetValueOrDefault(Sections.Nri));
                cleanup.AddParam("@Nominees", SqlDbType.Bit, kyc.SectionApplies.GetValueOrDefault(Sections.Nominees, true));
                await cleanup.ExecuteNonQueryAsync(ct);
            }
        }, ct);

    public Task SavePersonalAsync(int clientId, ClientPersonalDetails d, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Personal, edit, async (connection, tx) =>
        {
            // Update if there is a row, otherwise insert. Inside the transaction, so two saves can't both insert.
            await using var command = connection.Command("""
                UPDATE dbo.ClientPersonalDetails
                SET FatherOrSpouseName = @Father, Occupation = @Occupation, AnnualIncomeBand = @Income,
                    AddressLine1 = @Line1, AddressLine2 = @Line2, City = @City, State = @State, Pincode = @Pincode,
                    TaxResidency = @Tax, EnteredByRole = @Role, UpdatedByUserId = @UserId, UpdatedAt = @At
                WHERE ClientId = @ClientId;
                IF @@ROWCOUNT = 0
                    INSERT dbo.ClientPersonalDetails (ClientId, FatherOrSpouseName, Occupation, AnnualIncomeBand, AddressLine1, AddressLine2,
                                                      City, State, Pincode, TaxResidency, EnteredByRole, UpdatedByUserId, UpdatedAt)
                    VALUES (@ClientId, @Father, @Occupation, @Income, @Line1, @Line2, @City, @State, @Pincode, @Tax, @Role, @UserId, @At);
                """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Father", SqlDbType.NVarChar, d.FatherOrSpouseName, 150);
            command.AddParam("@Occupation", SqlDbType.VarChar, d.Occupation, 30);
            command.AddParam("@Income", SqlDbType.VarChar, d.AnnualIncomeBand, 20);
            command.AddParam("@Line1", SqlDbType.NVarChar, d.AddressLine1, 200);
            command.AddParam("@Line2", SqlDbType.NVarChar, d.AddressLine2, 200);
            command.AddParam("@City", SqlDbType.NVarChar, d.City, 80);
            command.AddParam("@State", SqlDbType.NVarChar, d.State, 80);
            command.AddParam("@Pincode", SqlDbType.Char, d.Pincode, 6);
            command.AddParam("@Tax", SqlDbType.VarChar, d.TaxResidency, 10);
            AddEditor(command, edit);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task SaveHolderAsync(int clientId, ClientHolder holder, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, SectionOf(holder.HolderRole), edit, (connection, tx) => UpsertHolderAsync(connection, tx, clientId, holder, edit, ct), ct);

    public Task RemoveHolderAsync(int clientId, string holderRole, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, SectionOf(holderRole), edit, async (connection, tx) =>
        {
            // Removing the second holder moves a third holder up, so the order stays Second, Third.
            await using var command = connection.Command("""
                DELETE dbo.ClientHolders WHERE ClientId = @ClientId AND HolderRole = @Role;
                IF @Role = 'Second'
                    UPDATE dbo.ClientHolders SET HolderRole = 'Second' WHERE ClientId = @ClientId AND HolderRole = 'Third';
                """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Role", SqlDbType.VarChar, holderRole, 12);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task SaveNriAsync(int clientId, ClientNriDetails d, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Nri, edit, async (connection, tx) =>
        {
            await using var command = connection.Command("""
                UPDATE dbo.ClientNriDetails
                SET NriAccountType = @Type, CountryOfResidence = @Country, OverseasAddress = @Address, OverseasCity = @City,
                    PassportNumberDemo = @Passport, EnteredByRole = @Role, UpdatedByUserId = @UserId, UpdatedAt = @At
                WHERE ClientId = @ClientId;
                IF @@ROWCOUNT = 0
                    INSERT dbo.ClientNriDetails (ClientId, NriAccountType, CountryOfResidence, OverseasAddress, OverseasCity, PassportNumberDemo,
                                                 EnteredByRole, UpdatedByUserId, UpdatedAt)
                    VALUES (@ClientId, @Type, @Country, @Address, @City, @Passport, @Role, @UserId, @At);
                """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Type", SqlDbType.Char, d.NriAccountType, 3);
            command.AddParam("@Country", SqlDbType.NVarChar, d.CountryOfResidence, 60);
            command.AddParam("@Address", SqlDbType.NVarChar, d.OverseasAddress, 250);
            command.AddParam("@City", SqlDbType.NVarChar, d.OverseasCity, 80);
            command.AddParam("@Passport", SqlDbType.Char, d.PassportNumberDemo, 8);
            AddEditor(command, edit);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public async Task<int> SaveNomineeAsync(int clientId, Nominee n, SectionEdit edit, CancellationToken ct = default)
    {
        var id = n.NomineeId;
        await InTransactionAsync(clientId, Sections.Nominees, edit, async (connection, tx) =>
        {
            await using var command = connection.Command(n.NomineeId == 0
                ? """
                  INSERT dbo.ClientNominees (ClientId, FullName, Relationship, DateOfBirth, SharePercent, GuardianName, EnteredByRole, UpdatedByUserId, UpdatedAt)
                  OUTPUT INSERTED.NomineeId
                  VALUES (@ClientId, @Name, @Relationship, @Dob, @Share, @Guardian, @Role, @UserId, @At);
                  UPDATE dbo.ClientOnboarding SET NomineeDecision = 'Nominate' WHERE ClientId = @ClientId;
                  """
                : """
                  UPDATE dbo.ClientNominees
                  SET FullName = @Name, Relationship = @Relationship, DateOfBirth = @Dob, SharePercent = @Share, GuardianName = @Guardian,
                      EnteredByRole = @Role, UpdatedByUserId = @UserId, UpdatedAt = @At
                  OUTPUT INSERTED.NomineeId
                  WHERE NomineeId = @NomineeId AND ClientId = @ClientId;
                  """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@NomineeId", SqlDbType.Int, n.NomineeId);
            command.AddParam("@Name", SqlDbType.NVarChar, n.FullName, 150);
            command.AddParam("@Relationship", SqlDbType.NVarChar, n.Relationship, 30);
            command.AddParam("@Dob", SqlDbType.Date, n.DateOfBirth);
            command.AddDecimal("@Share", n.SharePercent, 5, 2);
            command.AddParam("@Guardian", SqlDbType.NVarChar, n.GuardianName, 150);
            AddEditor(command, edit);
            id = await command.ExecuteScalarAsync(ct) as int? ?? throw new BusinessRuleException("That nominee was not found.");
        }, ct);
        return id;
    }

    public Task RemoveNomineeAsync(int clientId, int nomineeId, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Nominees, edit, async (connection, tx) =>
        {
            await using var command = connection.Command("DELETE dbo.ClientNominees WHERE NomineeId = @NomineeId AND ClientId = @ClientId;", tx);
            command.AddParam("@NomineeId", SqlDbType.Int, nomineeId);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task SetNomineeDecisionAsync(int clientId, string decision, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Nominees, edit, async (connection, tx) =>
        {
            await using var command = connection.Command("""
                UPDATE dbo.ClientOnboarding SET NomineeDecision = @Decision WHERE ClientId = @ClientId;
                IF @Decision = 'OptOut' DELETE dbo.ClientNominees WHERE ClientId = @ClientId;
                """, tx);
            command.AddParam("@Decision", SqlDbType.VarChar, decision, 10);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task SaveBankAsync(int clientId, BankDetails b, SectionEdit edit, CancellationToken ct = default) =>
        InTransactionAsync(clientId, Sections.Bank, edit, async (connection, tx) =>
        {
            await using var command = connection.Command("""
                UPDATE dbo.ClientBankDetails
                SET AccountHolderName = @Holder, BankName = @Bank, AccountNumberLast4 = @Last4, IFSC = @Ifsc, AccountType = @Type,
                    EnteredByRole = @Role, UpdatedByUserId = @UserId, UpdatedAt = @At
                WHERE ClientId = @ClientId;
                IF @@ROWCOUNT = 0
                    INSERT dbo.ClientBankDetails (ClientId, AccountHolderName, BankName, AccountNumberLast4, IFSC, AccountType, EnteredByRole, UpdatedByUserId, UpdatedAt)
                    VALUES (@ClientId, @Holder, @Bank, @Last4, @Ifsc, @Type, @Role, @UserId, @At);
                """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Holder", SqlDbType.NVarChar, b.AccountHolderName, 150);
            command.AddParam("@Bank", SqlDbType.NVarChar, b.BankName, 100);
            command.AddParam("@Last4", SqlDbType.Char, b.AccountNumberLast4, 4);
            command.AddParam("@Ifsc", SqlDbType.Char, b.Ifsc, 11);
            command.AddParam("@Type", SqlDbType.VarChar, b.AccountType, 10);
            AddEditor(command, edit);
            await command.ExecuteNonQueryAsync(ct);
        }, ct);

    public async Task<int> AddDocumentAsync(int clientId, NewDocument doc, SectionEdit edit, CancellationToken ct = default)
    {
        var id = 0;
        await InTransactionAsync(clientId, Sections.Documents, edit, async (connection, tx) =>
        {
            // The old file of this type stays in the table for history but is no longer the current one.
            await using var command = connection.Command("""
                UPDATE dbo.ClientDocuments SET IsCurrent = 0 WHERE ClientId = @ClientId AND DocumentType = @Type AND IsCurrent = 1;
                INSERT dbo.ClientDocuments (ClientId, DocumentType, OriginalFileName, ContentType, SizeBytes, Sha256, Content,
                                            UploadedByRole, UploadedByUserId, UploadedAt)
                OUTPUT INSERTED.DocumentId
                VALUES (@ClientId, @Type, @FileName, @ContentType, @Size, @Sha256, @Content, @Role, @UserId, @At);
                """, tx);
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Type", SqlDbType.VarChar, doc.DocumentType, 30);
            command.AddParam("@FileName", SqlDbType.NVarChar, WorkflowSql.Truncate(doc.OriginalFileName, 200), 200);
            command.AddParam("@ContentType", SqlDbType.VarChar, doc.ContentType, 50);
            command.AddParam("@Size", SqlDbType.Int, doc.Content.Length);
            command.AddParam("@Sha256", SqlDbType.Binary, SHA256.HashData(doc.Content), 32);
            command.AddParam("@Content", SqlDbType.VarBinary, doc.Content, -1);   // -1 means VARBINARY(MAX)
            AddEditor(command, edit);
            id = (int)(await command.ExecuteScalarAsync(ct))!;
        }, ct);
        return id;
    }

    public async Task<DocumentFile?> GetDocumentFileAsync(int clientId, int documentId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        // The ClientId condition means a document id from another client's account returns nothing.
        await using var command = connection.Command(
            "SELECT OriginalFileName, ContentType, Content FROM dbo.ClientDocuments WHERE DocumentId = @DocumentId AND ClientId = @ClientId;");
        command.AddParam("@DocumentId", SqlDbType.Int, documentId);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new DocumentFile(r.Str("OriginalFileName"), r.Str("ContentType"), (byte[])r["Content"]);
    }

    public async Task SaveRiskProfileAsync(int clientId, string riskProfile, int riskScore, DateTime at, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(
            "UPDATE dbo.Clients SET RiskProfile = @Profile, RiskScore = @Score, RiskProfiledAt = @At WHERE ClientId = @ClientId;");
        command.AddParam("@Profile", SqlDbType.VarChar, riskProfile, 20);
        command.AddParam("@Score", SqlDbType.TinyInt, riskScore);
        command.AddParam("@At", SqlDbType.DateTime2, at);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Runs a section's data change and its workflow bookkeeping in one transaction.</summary>
    private async Task InTransactionAsync(int clientId, string section, SectionEdit edit, Func<SqlConnection, SqlTransaction, Task> write, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await write(connection, tx);
            await WorkflowSql.ApplyEditAsync(connection, tx, clientId, section, edit, ct);
            await tx.CommitAsync(ct);
        }
        catch (SqlException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            throw new DuplicateValueException("This PAN is already registered to another account.");
        }
    }

    private static async Task UpsertHolderAsync(SqlConnection connection, SqlTransaction tx, int clientId, ClientHolder h, SectionEdit edit, CancellationToken ct)
    {
        await using var command = connection.Command("""
            UPDATE dbo.ClientHolders
            SET FullName = @Name, DateOfBirth = @Dob, Gender = @Gender, PanDemo = @Pan, RelationshipToPrimary = @Relationship,
                Mobile = @Mobile, Email = @Email, EnteredByRole = @Role, UpdatedByUserId = @UserId, UpdatedAt = @At
            WHERE ClientId = @ClientId AND HolderRole = @HolderRole;
            IF @@ROWCOUNT = 0
                INSERT dbo.ClientHolders (ClientId, HolderRole, FullName, DateOfBirth, Gender, PanDemo, RelationshipToPrimary, Mobile, Email,
                                          EnteredByRole, UpdatedByUserId, UpdatedAt)
                VALUES (@ClientId, @HolderRole, @Name, @Dob, @Gender, @Pan, @Relationship, @Mobile, @Email, @Role, @UserId, @At);
            """, tx);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        command.AddParam("@HolderRole", SqlDbType.VarChar, h.HolderRole, 12);
        command.AddParam("@Name", SqlDbType.NVarChar, h.FullName, 150);
        command.AddParam("@Dob", SqlDbType.Date, h.DateOfBirth);
        command.AddParam("@Gender", SqlDbType.VarChar, h.Gender, 10);
        command.AddParam("@Pan", SqlDbType.Char, h.PanDemo, 10);
        command.AddParam("@Relationship", SqlDbType.NVarChar, h.RelationshipToPrimary, 30);
        command.AddParam("@Mobile", SqlDbType.VarChar, h.Mobile, 10);
        command.AddParam("@Email", SqlDbType.NVarChar, h.Email, 256);
        AddEditor(command, edit);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AddEditor(SqlCommand command, SectionEdit edit)
    {
        command.AddParam("@Role", SqlDbType.VarChar, edit.Role, 10);
        command.AddParam("@UserId", SqlDbType.Int, edit.UserId);
        command.AddParam("@At", SqlDbType.DateTime2, edit.At);
    }

    private static string SectionOf(string holderRole) => holderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders;
}
