START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE TABLE "DuelRooms" (
        "Id" uuid NOT NULL,
        "HostId" uuid NOT NULL,
        "OpponentId" uuid,
        "InviteHash" character varying(64) NOT NULL,
        "StateJson" jsonb NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ExpiresAtUtc" timestamp with time zone NOT NULL,
        "NextActionAtUtc" timestamp with time zone,
        "InstanceId" character varying(40) NOT NULL,
        CONSTRAINT "PK_DuelRooms" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_DuelRooms_AspNetUsers_HostId" FOREIGN KEY ("HostId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_DuelRooms_AspNetUsers_OpponentId" FOREIGN KEY ("OpponentId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE TABLE "DuelCommandReceipts" (
        "RoomId" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "CommandId" uuid NOT NULL,
        "Fingerprint" character varying(64) NOT NULL,
        "ResponseJson" jsonb NOT NULL,
        CONSTRAINT "PK_DuelCommandReceipts" PRIMARY KEY ("RoomId", "ActorId", "CommandId"),
        CONSTRAINT "FK_DuelCommandReceipts_DuelRooms_RoomId" FOREIGN KEY ("RoomId") REFERENCES "DuelRooms" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE TABLE "DuelMatchResults" (
        "Id" uuid NOT NULL,
        "RoomId" uuid NOT NULL,
        "HostId" uuid NOT NULL,
        "OpponentId" uuid NOT NULL,
        "WinnerId" uuid,
        "Outcome" character varying(30) NOT NULL,
        "Difficulty" character varying(20) NOT NULL,
        "FinishedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_DuelMatchResults" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_DuelMatchResults_DuelRooms_RoomId" FOREIGN KEY ("RoomId") REFERENCES "DuelRooms" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelMatchResults_HostId_FinishedAtUtc" ON "DuelMatchResults" ("HostId", "FinishedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelMatchResults_OpponentId_FinishedAtUtc" ON "DuelMatchResults" ("OpponentId", "FinishedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelMatchResults_RoomId" ON "DuelMatchResults" ("RoomId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelRooms_HostId" ON "DuelRooms" ("HostId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelRooms_NextActionAtUtc" ON "DuelRooms" ("NextActionAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    CREATE INDEX "IX_DuelRooms_OpponentId" ON "DuelRooms" ("OpponentId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215213254_GridDuels') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261215213254_GridDuels', '8.0.11');
    END IF;
END $EF$;
COMMIT;

