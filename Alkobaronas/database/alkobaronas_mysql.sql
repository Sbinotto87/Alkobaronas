-- ============================================================
-- Alkobaronas provider database - MySQL / MariaDB (phpMyAdmin)
-- phpMyAdmin -> Import -> choose this file -> Go.
-- Same tables/columns the app creates itself, so both ways work.
-- ============================================================
CREATE DATABASE IF NOT EXISTS `alkobaronas` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE `alkobaronas`;

CREATE TABLE IF NOT EXISTS `Categories` (
  `Id`   INT NOT NULL AUTO_INCREMENT,
  `Name` VARCHAR(40) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Categories_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Products` (
  `Id`          INT NOT NULL AUTO_INCREMENT,
  `Name`        VARCHAR(120) NOT NULL,
  `Brand`       VARCHAR(80)  NOT NULL DEFAULT '',
  `CategoryId`  INT NOT NULL,
  `BulkCost`    DECIMAL(10,2) NOT NULL DEFAULT 0,
  `RetailPrice` DECIMAL(10,2) NOT NULL DEFAULT 0,
  `Stock`       INT NOT NULL DEFAULT 0,
  `Unit`        VARCHAR(20)  NOT NULL DEFAULT 'cases',
  `Volume`      VARCHAR(40)  NOT NULL DEFAULT '',
  `Abv`         VARCHAR(20)  NOT NULL DEFAULT '',
  `Description` VARCHAR(1000) NOT NULL DEFAULT '',
  `Tags`        VARCHAR(200) NOT NULL DEFAULT '',
  `ImageUrl`    VARCHAR(300) NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Products_CategoryId` (`CategoryId`),
  CONSTRAINT `FK_Products_Categories_CategoryId` FOREIGN KEY (`CategoryId`)
    REFERENCES `Categories` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- A promotion targets EITHER a product OR a category (the other column stays NULL).
CREATE TABLE IF NOT EXISTS `Discounts` (
  `Id`         INT NOT NULL AUTO_INCREMENT,
  `Name`       VARCHAR(80) NOT NULL DEFAULT 'Promotion',
  `Percentage` DECIMAL(5,2) NOT NULL,
  `StartDate`  DATE NOT NULL,
  `EndDate`    DATE NOT NULL,
  `ProductId`  INT NULL,
  `CategoryId` INT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Discounts_ProductId` (`ProductId`),
  KEY `IX_Discounts_CategoryId` (`CategoryId`),
  CONSTRAINT `FK_Discounts_Products_ProductId` FOREIGN KEY (`ProductId`)
    REFERENCES `Products` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Discounts_Categories_CategoryId` FOREIGN KEY (`CategoryId`)
    REFERENCES `Categories` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- ---------------- starter data (skip this part if you already have data) ----------------
INSERT INTO `Categories` (`Name`) VALUES ('Wine'), ('Beer'), ('Ciders'), ('Spirits');

INSERT INTO `Products` (`Name`,`Brand`,`CategoryId`,`BulkCost`,`RetailPrice`,`Stock`,`Unit`,`Volume`,`Abv`,`Description`,`Tags`,`ImageUrl`) VALUES
('Cabernet Sauvignon','Reserve Estates',(SELECT `Id` FROM `Categories` WHERE `Name`='Wine'),14.50,24.99,45,'cases','750ml','13.5% ABV','Rich full-bodied red wine with deep notes of blackberry, cassis, and a hint of French oak finish.','Red Wine,Reserve,Dry','/img/menu/wine1.jpg'),
('Hazy IPA','Craft Brew Co.',(SELECT `Id` FROM `Categories` WHERE `Name`='Beer'),8.20,14.99,32,'cases','4-pack (330ml)','6.8% ABV','Juicy, unfiltered India Pale Ale loaded with tropical citrus and stone fruit hop aromas.','IPA,Craft,Unfiltered','/img/menu/beer1.jpg'),
('Crisp Orchard Apple Cider','Orchard House',(SELECT `Id` FROM `Categories` WHERE `Name`='Ciders'),6.75,11.99,18,'cases','4-pack (500ml)','4.5% ABV','Crafted from hand-picked fresh pressed heritage apples. Naturally gluten-free.','Gluten-Free,Sweet,Refreshing','/img/menu/cider1.jpg'),
('Small Batch Bourbon','Kentucky Heritage',(SELECT `Id` FROM `Categories` WHERE `Name`='Spirits'),28.00,49.99,14,'cases','750ml','45.0% ABV','Small batch bourbon aged in charred oak with notes of caramel, vanilla and toasted spice.','Bourbon,Oak,Sipping','/img/menu/spirit1.jpg'),
('Sparkling Prosecco DOC','Villa Bella',(SELECT `Id` FROM `Categories` WHERE `Name`='Wine'),10.00,18.99,27,'cases','750ml','11.0% ABV','Light and lively sparkling wine with crisp green apple, pear and white blossom aromas.','Sparkling,Dry,Celebration','/img/menu/wine2.jpg'),
('London Dry Gin','Botanist Guild',(SELECT `Id` FROM `Categories` WHERE `Name`='Spirits'),21.50,36.99,20,'cases','750ml','40.0% ABV','Distilled with hand-forged botanicals, juniper berries, fresh cucumber, and citrus peel.','Gin,Botanical,Cocktail','/img/menu/spirit2.jpg');

INSERT INTO `Discounts` (`Name`,`Percentage`,`StartDate`,`EndDate`,`ProductId`,`CategoryId`) VALUES
('Winter Wine Sale', 15, CURDATE() + INTERVAL 3 DAY, CURDATE() + INTERVAL 17 DAY, NULL, (SELECT `Id` FROM `Categories` WHERE `Name`='Wine')),
('Gin Week',         20, CURDATE() - INTERVAL 2 DAY, CURDATE() + INTERVAL 5 DAY,  (SELECT `Id` FROM `Products` WHERE `Name`='London Dry Gin'), NULL);

-- ---------------- purchase history (used by the Employee "User List" page) ----------------
CREATE TABLE IF NOT EXISTS `Customers` (
  `Id` INT NOT NULL AUTO_INCREMENT,
  `FullName` VARCHAR(100) NOT NULL,
  `Email` VARCHAR(120) NOT NULL DEFAULT '',
  `Phone` VARCHAR(40) NOT NULL DEFAULT '',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Orders` (
  `Id` INT NOT NULL AUTO_INCREMENT,
  `CustomerId` INT NOT NULL,
  `OrderDate` DATETIME(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Orders_CustomerId` (`CustomerId`),
  CONSTRAINT `FK_Orders_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `OrderItems` (
  `Id` INT NOT NULL AUTO_INCREMENT,
  `OrderId` INT NOT NULL,
  `ProductId` INT NULL,
  `ProductName` VARCHAR(120) NOT NULL,
  `UnitPrice` DECIMAL(10,2) NOT NULL,
  `Quantity` INT NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_OrderItems_OrderId` (`OrderId`),
  KEY `IX_OrderItems_ProductId` (`ProductId`),
  CONSTRAINT `FK_OrderItems_Orders_OrderId` FOREIGN KEY (`OrderId`) REFERENCES `Orders` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_OrderItems_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
