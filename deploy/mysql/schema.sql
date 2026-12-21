CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) CHARACTER SET utf8mb4 NOT NULL,
    `ProductVersion` varchar(32) CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK___EFMigrationsHistory` PRIMARY KEY (`MigrationId`)
) CHARACTER SET=utf8mb4;

START TRANSACTION;
DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    ALTER DATABASE CHARACTER SET utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `AuditLogs` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `UserId` varchar(32) CHARACTER SET utf8mb4 NULL,
        `UserName` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `Action` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `EntityType` varchar(64) CHARACTER SET utf8mb4 NULL,
        `EntityId` varchar(64) CHARACTER SET utf8mb4 NULL,
        `Detail` varchar(1000) CHARACTER SET utf8mb4 NULL,
        `IpAddress` varchar(64) CHARACTER SET utf8mb4 NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        CONSTRAINT `PK_AuditLogs` PRIMARY KEY (`Id`)
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `DeviceGroups` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Name` varchar(100) CHARACTER SET utf8mb4 NOT NULL,
        `Description` varchar(300) CHARACTER SET utf8mb4 NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        CONSTRAINT `PK_DeviceGroups` PRIMARY KEY (`Id`)
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `Inspections` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `Station` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `ProductCode` varchar(64) CHARACTER SET utf8mb4 NULL,
        `BatchNo` varchar(64) CHARACTER SET utf8mb4 NULL,
        `Result` varchar(8) CHARACTER SET utf8mb4 NOT NULL,
        `DefectType` varchar(64) CHARACTER SET utf8mb4 NULL,
        `Confidence` double NULL,
        `MeasuredWidthMm` double NULL,
        `MeasuredHeightMm` double NULL,
        `StandardWidthMm` double NULL,
        `ToleranceMm` double NULL,
        `DurationMs` int NOT NULL,
        `ImagePath` varchar(500) CHARACTER SET utf8mb4 NULL,
        `Source` varchar(32) CHARACTER SET utf8mb4 NULL,
        `OperatorName` varchar(64) CHARACTER SET utf8mb4 NULL,
        `Notes` varchar(500) CHARACTER SET utf8mb4 NULL,
        `InspectedAtUtc` datetime(6) NOT NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        CONSTRAINT `PK_Inspections` PRIMARY KEY (`Id`)
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `Users` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `UserName` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `DisplayName` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `PasswordHash` varchar(256) CHARACTER SET utf8mb4 NOT NULL,
        `Role` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
        `IsActive` tinyint(1) NOT NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        `LastLoginAtUtc` datetime(6) NULL,
        CONSTRAINT `PK_Users` PRIMARY KEY (`Id`)
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `Devices` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Code` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `Name` varchar(100) CHARACTER SET utf8mb4 NOT NULL,
        `GroupId` int NOT NULL,
        `Model` varchar(100) CHARACTER SET utf8mb4 NULL,
        `Location` varchar(200) CHARACTER SET utf8mb4 NULL,
        `Unit` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
        `WarningThreshold` double NULL,
        `CriticalThreshold` double NULL,
        `IsEnabled` tinyint(1) NOT NULL,
        `LastSeenAtUtc` datetime(6) NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        `UpdatedAtUtc` datetime(6) NOT NULL,
        CONSTRAINT `PK_Devices` PRIMARY KEY (`Id`),
        CONSTRAINT `FK_Devices_DeviceGroups_GroupId` FOREIGN KEY (`GroupId`) REFERENCES `DeviceGroups` (`Id`) ON DELETE RESTRICT
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `Alarms` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `DeviceId` int NOT NULL,
        `Severity` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
        `Message` varchar(300) CHARACTER SET utf8mb4 NOT NULL,
        `TriggerValue` double NOT NULL,
        `Status` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        `AcknowledgedAtUtc` datetime(6) NULL,
        `AcknowledgedBy` varchar(64) CHARACTER SET utf8mb4 NULL,
        `ResolvedAtUtc` datetime(6) NULL,
        `ResolvedBy` varchar(64) CHARACTER SET utf8mb4 NULL,
        CONSTRAINT `PK_Alarms` PRIMARY KEY (`Id`),
        CONSTRAINT `FK_Alarms_Devices_DeviceId` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON DELETE CASCADE
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `DeviceCommands` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `DeviceId` int NOT NULL,
        `Type` varchar(40) CHARACTER SET utf8mb4 NOT NULL,
        `PayloadJson` varchar(2000) CHARACTER SET utf8mb4 NULL,
        `Status` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
        `CreatedBy` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
        `CreatedAtUtc` datetime(6) NOT NULL,
        `SentAtUtc` datetime(6) NULL,
        `CompletedAtUtc` datetime(6) NULL,
        `ResultMessage` varchar(500) CHARACTER SET utf8mb4 NULL,
        CONSTRAINT `PK_DeviceCommands` PRIMARY KEY (`Id`),
        CONSTRAINT `FK_DeviceCommands_Devices_DeviceId` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON DELETE CASCADE
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE TABLE `Telemetry` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `DeviceId` int NOT NULL,
        `Value` double NOT NULL,
        `Quality` varchar(16) CHARACTER SET utf8mb4 NULL,
        `SampleId` varchar(64) CHARACTER SET utf8mb4 NULL,
        `CollectedAtUtc` datetime(6) NOT NULL,
        `ReceivedAtUtc` datetime(6) NOT NULL,
        CONSTRAINT `PK_Telemetry` PRIMARY KEY (`Id`),
        CONSTRAINT `FK_Telemetry_Devices_DeviceId` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON DELETE CASCADE
    ) CHARACTER SET=utf8mb4;

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Alarms_CreatedAtUtc` ON `Alarms` (`CreatedAtUtc`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Alarms_DeviceId_Status` ON `Alarms` (`DeviceId`, `Status`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_AuditLogs_CreatedAtUtc` ON `AuditLogs` (`CreatedAtUtc`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_DeviceCommands_DeviceId_Status` ON `DeviceCommands` (`DeviceId`, `Status`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE UNIQUE INDEX `IX_DeviceGroups_Name` ON `DeviceGroups` (`Name`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE UNIQUE INDEX `IX_Devices_Code` ON `Devices` (`Code`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Devices_GroupId` ON `Devices` (`GroupId`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Inspections_InspectedAtUtc` ON `Inspections` (`InspectedAtUtc`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Inspections_Result` ON `Inspections` (`Result`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE INDEX `IX_Telemetry_DeviceId_CollectedAtUtc` ON `Telemetry` (`DeviceId`, `CollectedAtUtc`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE UNIQUE INDEX `IX_Telemetry_DeviceId_SampleId` ON `Telemetry` (`DeviceId`, `SampleId`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    CREATE UNIQUE INDEX `IX_Users_UserName` ON `Users` (`UserName`);

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

DROP PROCEDURE IF EXISTS MigrationsScript;
DELIMITER //
CREATE PROCEDURE MigrationsScript()
BEGIN
    IF NOT EXISTS(SELECT 1 FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221033417_InitialCreate') THEN

    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261221033417_InitialCreate', '9.0.23');

    END IF;
END //
DELIMITER ;
CALL MigrationsScript();
DROP PROCEDURE MigrationsScript;

COMMIT;

