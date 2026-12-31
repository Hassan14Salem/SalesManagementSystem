import assert from "node:assert/strict";
import { test } from "node:test";
import { allNavItems, canAccess, getVisibleGroups } from "../.test-dist/auth/navigationAccess.js";

function makeUser(roleNameEn, permissions) {
  return {
    id: 1,
    username: "testuser",
    fullNameAr: "مستخدم",
    fullNameEn: "Test User",
    roleId: 1,
    roleNameAr: roleNameEn,
    roleNameEn,
    canAccessAllWarehouses: false,
    permissions,
    assignedWarehouseIds: []
  };
}

function findNav(key) {
  const item = allNavItems.find((i) => i.key === key);
  assert.ok(item, `Nav item '${key}' must exist`);
  return item;
}

test("Admin with Reports.View can access reports and dashboard, but without Treasury.View cannot access financial/salaries", () => {
  const adminWithReportsOnly = makeUser("Admin", ["Reports.View"]);

  assert.equal(canAccess(findNav("reports"), adminWithReportsOnly), true);
  assert.equal(canAccess(findNav("dashboard"), adminWithReportsOnly), true);
  assert.equal(canAccess(findNav("financial"), adminWithReportsOnly), false);
  assert.equal(canAccess(findNav("security"), adminWithReportsOnly), false);
  assert.equal(canAccess(findNav("settings"), adminWithReportsOnly), false);
});

test("Lowercase roleNameEn 'admin' does not bypass requiredPerms when permissions array is empty", () => {
  const adminNoPerms = makeUser("admin", []);
  const visibleKeys = getVisibleGroups(adminNoPerms).flatMap((g) => g.items.map((i) => i.key));

  assert.deepEqual(visibleKeys, ["notifications"]);
  assert.equal(canAccess(findNav("sales"), adminNoPerms), false);
  assert.equal(canAccess(findNav("financial"), adminNoPerms), false);
  assert.equal(canAccess(findNav("reports"), adminNoPerms), false);
});

test("Admin with explicitly granted permissions accesses all corresponding pages", () => {
  const allExplicitPermissions = Array.from(new Set(allNavItems.flatMap((i) => i.requiredPerms)));
  const fullAdmin = makeUser("Admin", allExplicitPermissions);
  const visibleKeys = getVisibleGroups(fullAdmin).flatMap((g) => g.items.map((i) => i.key));

  assert.equal(visibleKeys.length, allNavItems.length);
  for (const item of allNavItems) {
    assert.equal(canAccess(item, fullAdmin), true, `Expected full Admin to access '${item.key}'`);
  }
});

test("Normal users follow identical explicit permission checks", () => {
  const rep = makeUser("Sales Representative", ["Sales.View", "MasterData.Catalog.View"]);

  assert.equal(canAccess(findNav("sales"), rep), true);
  assert.equal(canAccess(findNav("catalog"), rep), true);
  assert.equal(canAccess(findNav("dashboard"), rep), true);
  assert.equal(canAccess(findNav("reports"), rep), false);
  assert.equal(canAccess(findNav("financial"), rep), false);
  assert.equal(canAccess(findNav("systemOperations"), rep), false);
});
