//! Serialize the effect of OS callbacks, not the calls to Start/Stop themselves.
//! Consumers must enqueue work. Calling back into scanning from a listener is unsafe.

use parking_lot::Mutex;

#[derive(Clone, Copy, Debug, Default, PartialEq)]
enum Phase {
    #[default]
    Stopped,
    Starting,
    Active,
}

#[derive(Default)]
pub(crate) struct Sessions {
    state: Mutex<(u64, Phase)>,
}

impl Sessions {
    pub fn begin(&self) -> u64 {
        let mut state = self.state.lock();
        state.0 = state.0.wrapping_add(1);
        state.1 = Phase::Starting;
        state.0
    }

    pub fn start(&self, id: u64, announce: impl FnOnce()) {
        let mut state = self.state.lock();
        if *state == (id, Phase::Starting) {
            state.1 = Phase::Active;
            announce();
        }
    }

    pub fn receive(&self, id: u64, process: impl FnOnce()) {
        let state = self.state.lock();
        if *state == (id, Phase::Active) {
            process();
        }
    }

    pub fn ordered(&self, process: impl FnOnce()) {
        let _guard = self.state.lock();
        process();
    }

    pub fn stop(&self, id: u64, clear: impl FnOnce()) {
        let mut state = self.state.lock();
        if state.0 == id && state.1 != Phase::Stopped {
            state.1 = Phase::Stopped;
            clear();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn late_callbacks_cannot_restart_or_clear_a_new_session() {
        let scan = Sessions::default();
        let first = scan.begin();
        scan.receive(first, || panic!("not ready"));
        scan.stop(first, || {});
        scan.start(first, || panic!("aborted during Start"));
        let next = scan.begin();
        scan.start(next, || {});
        scan.stop(first, || panic!("late stop"));
        scan.receive(first, || panic!("late packet"));
        let mut delivered = false;
        scan.receive(next, || delivered = true);
        scan.ordered(|| assert!(delivered));
        assert!(delivered);
        scan.stop(next, || {});
        scan.stop(next, || panic!("duplicate stop"));
        scan.receive(next, || panic!("closed"));
    }

    #[test]
    fn stopping_waits_for_an_accepted_packet_before_clearing_the_cache() {
        use std::sync::mpsc;
        use std::thread;
        let sessions = Sessions::default();
        let id = sessions.begin();
        sessions.start(id, || {});
        let cache = Mutex::new(false);
        thread::scope(|scope| {
            let (started, received) = mpsc::channel();
            let (resume, wait) = mpsc::channel();
            let scan = &sessions;
            let state = &cache;
            scope.spawn(move || {
                scan.receive(id, || {
                    started.send(()).unwrap();
                    wait.recv().unwrap();
                    *state.lock() = true;
                });
            });
            received.recv().unwrap();
            scope.spawn(|| sessions.stop(id, || *cache.lock() = false));
            resume.send(()).unwrap();
        });
        assert!(!*cache.lock());
    }
}
