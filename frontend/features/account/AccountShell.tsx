'use client';

import { useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { assetUrl } from '@/shared/api/assets';
import { getMyProfile, getProfileContent } from '@/shared/api/profiles';
import { getModerationAccess } from '@/features/moderation/api';
import { getIncomingFriendRequests } from '@/features/friends/api';
import { FRIENDS_CHANGED_EVENT } from '@/features/friends/friendEvents';
import { useTranslation } from '@/shared/i18n';
import { signOut, type CurrentUser } from './api';
import { ThemeToggle } from './ThemeToggle';
import { LanguageSwitcher } from './LanguageSwitcher';

// ── Shell ─────────────────────────────────────────────────────────────────────

export function Shell({
  user,
  children,
  wide = false,
}: {
  user: CurrentUser;
  children: React.ReactNode;
  wide?: boolean;
}) {
  const { t, locale } = useTranslation();
  const pathname = usePathname();
  const [moderator, setModerator] = useState(false);
  const [pendingRequests, setPendingRequests] = useState(0);
  const [profileName, setProfileName] = useState<string | null>(null);
  const [avatar, setAvatar] = useState<{ assetId: string; alt: string } | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  const burgerRef = useRef<HTMLButtonElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const displayName = profileName ?? user.name ?? user.userId.slice(0, 8) + '…';

  useEffect(() => {
    let active = true;
    getModerationAccess()
      .then((value) => {
        if (active) setModerator(value);
      })
      .catch(() => {});
    getMyProfile()
      .then(async (profile) => {
        if (!active || !profile) return;
        setProfileName(profile.displayName);
        const content = await getProfileContent(profile.id).catch(() => null);
        if (active && content) setAvatar(content.content.avatar);
      })
      .catch(() => {});
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    let active = true;
    const loadPending = (): void => {
      getIncomingFriendRequests()
        .then((items) => {
          if (active) setPendingRequests(items.length);
        })
        .catch(() => {});
    };
    const onFriendsChanged = (event: Event): void => {
      const count = (event as CustomEvent<{ count?: number }>).detail?.count;
      if (typeof count === 'number') setPendingRequests(count);
      else loadPending();
    };
    loadPending();
    window.addEventListener(FRIENDS_CHANGED_EVENT, onFriendsChanged);
    return () => {
      active = false;
      window.removeEventListener(FRIENDS_CHANGED_EVENT, onFriendsChanged);
    };
  }, [pathname]);

  useEffect(() => {
    setMenuOpen(false);
  }, [pathname]);

  useEffect(() => {
    if (!menuOpen) return;
    closeRef.current?.focus();
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false);
        burgerRef.current?.focus();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => {
      document.body.style.overflow = previousOverflow;
      window.removeEventListener('keydown', onKeyDown);
    };
  }, [menuOpen]);

  const initial = displayName.trim().charAt(0).toUpperCase() || '?';
  return (
    <div
      style={{
        minHeight: '100vh',
        background: 'var(--bg)',
        display: 'flex',
        flexDirection: 'column',
      }}
    >
      <a href="#main-content" className="os-skip-link">
        {t.shell.skipToContent}
      </a>
      <header className="os-topbar">
        <button
          ref={burgerRef}
          type="button"
          className="os-burger"
          aria-label={menuOpen ? t.shell.closeMenu : t.shell.menu}
          aria-expanded={menuOpen}
          aria-controls="os-main-menu"
          onClick={() => setMenuOpen((open) => !open)}
        >
          <span />
          <span />
          <span />
        </button>
      </header>
      <div
        className={`os-drawer-backdrop${menuOpen ? ' open' : ''}`}
        onClick={() => setMenuOpen(false)}
        aria-hidden="true"
      />
      <aside
        id="os-main-menu"
        className={`os-drawer${menuOpen ? ' open' : ''}`}
        aria-label={t.shell.navigation}
        aria-hidden={!menuOpen}
      >
        <div className="os-drawer-head">
          <Link href="/profile" className="os-drawer-brand" onClick={() => setMenuOpen(false)}>
            ✦ OurSpace
          </Link>
          <button
            ref={closeRef}
            type="button"
            className="os-drawer-close"
            aria-label={t.shell.closeMenu}
            onClick={() => setMenuOpen(false)}
          >
            ×
          </button>
        </div>
        <Link
          href="/profile"
          className="os-drawer-profile"
          aria-current={pathname === '/profile' ? 'page' : undefined}
          onClick={() => setMenuOpen(false)}
        >
          {avatar ? (
            <img
              className="os-drawer-avatar"
              src={assetUrl(avatar.assetId)}
              alt={avatar.alt || displayName}
            />
          ) : (
            <span className="os-drawer-avatar os-drawer-avatar-fallback" aria-hidden="true">
              {initial}
            </span>
          )}
          <span className="os-drawer-profile-text">
            <strong>{displayName}</strong>
            <span>{t.shell.profile}</span>
          </span>
        </Link>
        <Link
          href="/friends"
          className="os-drawer-link os-drawer-friends-link"
          aria-current={pathname === '/friends' ? 'page' : undefined}
          onClick={() => setMenuOpen(false)}
        >
          <span>{t.shell.friends}</span>
          {pendingRequests > 0 && (
            <span
              className="os-drawer-badge"
              aria-label={`${t.shell.pendingFriendRequests}: ${pendingRequests}`}
            >
              {pendingRequests}
            </span>
          )}
        </Link>
        <Link
          href="/posts"
          className="os-drawer-link"
          aria-current={pathname === '/posts' ? 'page' : undefined}
          onClick={() => setMenuOpen(false)}
        >
          {t.shell.posts}
        </Link>
        {moderator && (
          <Link
            href="/moderation"
            className="os-drawer-link"
            aria-current={pathname === '/moderation' ? 'page' : undefined}
            onClick={() => setMenuOpen(false)}
          >
            {t.shell.moderation}
          </Link>
        )}
        <div className="os-drawer-section">
          <div className="os-drawer-row">
            <span>{t.shell.appearance}</span>
            <ThemeToggle />
          </div>
          <div className="os-drawer-row">
            <span>{t.shell.language}</span>
            <LanguageSwitcher />
          </div>
        </div>
        <div className="os-drawer-footer">
          <a
            href={`/bff/account/delete?locale=${locale}`}
            className="os-drawer-link os-drawer-delete"
            onClick={() => setMenuOpen(false)}
          >
            {t.shell.deleteAccount}
          </a>
          <button type="button" className="os-drawer-signout" onClick={() => void signOut()}>
            {t.shell.signOut}
          </button>
        </div>
      </aside>
      <main
        id="main-content"
        tabIndex={-1}
        style={{
          flex: 1,
          maxWidth: wide ? 1280 : 620,
          width: '100%',
          margin: '0 auto',
          padding: wide ? '34px 22px 56px' : '64px 22px 80px',
          animation: 'fadeIn 0.2s ease',
        }}
      >
        {children}
      </main>
    </div>
  );
}
