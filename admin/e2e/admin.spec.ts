import { expect, test } from '@playwright/test';
import { mockApi, signIn, TOKEN } from './fixtures';

test('sign-in form validates the token and opens the live dashboard', async ({ page }) => {
  await mockApi(page);
  await page.goto('/dashboard');
  await expect(page).toHaveURL(/\/login$/);

  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByText('Enter the administrator token.')).toBeVisible();

  await page.getByLabel('Administrator token').fill('wrong-token-123');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByText(/This token is not valid for this server/)).toBeVisible();

  await page.getByLabel('Administrator token').fill(TOKEN);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/dashboard$/);
  await expect(page.getByTestId('live-status')).toHaveText(/Live/);
  await expect(page.getByRole('cell', { name: 'archive.zip' })).toBeVisible();
  await expect(page.getByText('25 %')).toBeVisible();
});

test('sessions can be searched, filtered, sorted and opened', async ({ page, isMobile }) => {
  await mockApi(page);
  await signIn(page);
  if (isMobile) await page.getByRole('button', { name: 'Menu' }).click();
  await page.getByRole('link', { name: 'Sessions', exact: true }).click();

  await expect(page.locator('tbody tr')).toHaveCount(20);
  await expect(page.getByText('25 of 25 sessions')).toBeVisible();

  await page.getByLabel('Status').selectOption('failed');
  await expect(page.locator('tbody tr')).toHaveCount(6);
  await expect(page).toHaveURL(/status=failed/);

  await page.getByLabel('Status').selectOption('all');
  await page.getByLabel('Search').fill('syllabus');
  await expect(page.locator('tbody tr').first()).toContainText('syllabus.pdf');

  await page.getByRole('button', { name: /^Sent/ }).click();
  await expect(page.getByRole('columnheader', { name: /Sent/ })).toHaveAttribute('aria-sort', 'descending');

  await page.locator('tbody tr').first().click();
  await expect(page).toHaveURL(/\/sessions\/.+/);
  await expect(page.getByText('Byte range')).toBeVisible();

  await page.goto('/sessions/unknown-id');
  await expect(page.getByText('Session not found.')).toBeVisible();
});

test('a token rejected by the server (401) signs the user out with a reason', async ({ page }) => {
  const api = await mockApi(page);
  await signIn(page);
  await expect(page).toHaveURL(/\/dashboard$/);

  // The token is changed on the server. The dashboard refreshes its data on a timer, so the next request may
  // come at any moment; a reload makes it happen now instead of racing with a click.
  api.expireToken();
  await page.reload();

  await expect(page).toHaveURL(/\/login$/);
  await expect(page.getByText(/Your session has expired/)).toBeVisible();
  expect(await page.evaluate(() => sessionStorage.getItem('fsm.adminToken'))).toBeNull();
});
